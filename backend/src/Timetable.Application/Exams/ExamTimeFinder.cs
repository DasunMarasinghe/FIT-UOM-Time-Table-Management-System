using Timetable.Application.Academic;
using Timetable.Application.Halls;
using Timetable.Application.Halls.Matching;
using Timetable.Application.Timetable;
using Timetable.Application.Timetable.Clashes;
using Timetable.Domain.Timetable;

namespace Timetable.Application.Exams;

public enum ExamVenue { LectureHalls, ComputerLabs }

/// <summary>
/// A room held by another CA exam that is not in the timetable as a class, so the timetable's
/// own data does not show it as busy. TEMPORARY: only the first room of an exam is booked as a
/// class until the clash rules allow one class per exam room (see ExamService).
/// </summary>
public sealed record HeldRoom(Guid HallId, TimeRange Time);

public sealed record ExamTimeRequest
{
    public required Guid SemesterId { get; init; }

    public required Guid BatchId { get; init; }

    /// <summary>The lecturer who invigilates; they must be free for the whole exam.</summary>
    public required Guid LecturerId { get; init; }

    /// <summary>How many students sit the exam.</summary>
    public required int Students { get; init; }

    /// <summary>1 h, 1 h 30 min or 2 h.</summary>
    public required TimeSpan Duration { get; init; }

    public ExamVenue Venue { get; init; } = ExamVenue.LectureHalls;

    /// <summary>First and last date to search, e.g. the Monday of week 6 and the Friday of week 8.</summary>
    public required DateOnly From { get; init; }

    public required DateOnly To { get; init; }

    /// <summary>Only these days of the week; null for every teaching day.</summary>
    public IReadOnlyCollection<DayOfWeek>? Days { get; init; }

    /// <summary>The share of seats kept empty in each room, 0 to 50.</summary>
    public int SeatMarginPercent { get; init; }

    /// <summary>Dates when the batch already has another CA exam; those dates score lower.</summary>
    public IReadOnlySet<DateOnly> OtherExamDates { get; init; } = new HashSet<DateOnly>();

    /// <summary>Rooms held by other CA exams outside the timetable; they are busy at those times.</summary>
    public IReadOnlyList<HeldRoom> HeldRooms { get; init; } = [];

    /// <summary>Classes to ignore, e.g. the rooms of an exam that is being moved.</summary>
    public IReadOnlyCollection<Guid> ExcludedOccurrenceIds { get; init; } = [];

    public int Limit { get; init; } = 10;
}

/// <param name="Score">Higher is better, 0 to 100.</param>
public sealed record ExamTimeOption(
    DateOnly Date,
    TimeOnly Start,
    TimeOnly End,
    ExamRoomChoice Rooms,
    int Score,
    IReadOnlyList<string> Reasons);

/// <summary>
/// Owned by Member 2. Finds times for a CA exam: a teaching day in the chosen dates when the
/// batch has no class, the lecturer is free and not marked unavailable, and enough rooms of
/// the chosen type are open, not under maintenance and not booked for the whole exam.
///
/// Exams follow the timetable's own rules, so a booked exam never fails the clash check:
/// they start every 30 minutes from 08:15 (08:15, 08:45, 09:15, ...), end by 17:00, and
/// avoid lunch and Thursday's Union Hour; a 2-hour exam needs the usual 15-minute gap.
/// The best times use the fewest rooms, one building, no other exam for the batch that day,
/// and are earlier in the day.
/// </summary>
public sealed class ExamTimeFinder(
    IAcademicCalendar calendar,
    IHallCatalog catalog,
    IResourceFacts resourceFacts,
    IOccurrenceReader occurrences,
    TimeProvider clock)
{
    public const int StepMinutes = 30;

    /// <summary>No exam may end after this time.</summary>
    public static readonly TimeOnly LatestEnd = new(17, 0);

    public static readonly IReadOnlyList<TimeSpan> Lengths =
        [TimeSpan.FromMinutes(60), TimeSpan.FromMinutes(90), TimeSpan.FromMinutes(120)];

    private const int RoomPoints = 40;
    private const int PointsLostPerExtraRoom = 10;
    private const int OneBuildingPoints = 20;
    private const int NoOtherExamPoints = 25;
    private const int EarlinessPoints = 15;

    public async Task<IReadOnlyList<ExamTimeOption>> FindAsync(
        ExamTimeRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateRequest(request);

        var world = await LoadAsync(request, cancellationToken);
        if (world is null)
        {
            return [];
        }

        var options = new List<ExamTimeOption>();

        foreach (var date in world.Dates)
        {
            foreach (var (start, end) in StartTimes(date.DayOfWeek, request.Duration))
            {
                var freeRooms = FreeRooms(request, world, date, start, end);
                var rooms = freeRooms is null
                    ? null
                    : ExamRoomChooser.Choose(freeRooms, request.Students, request.SeatMarginPercent);

                if (rooms is not null)
                {
                    options.Add(Score(request, date, start, end, rooms));
                }
            }
        }

        return options
            .OrderByDescending(o => o.Score)
            .ThenBy(o => o.Date)
            .ThenBy(o => o.Start)
            .Take(request.Limit)
            .ToList();
    }

    /// <summary>
    /// The rooms of the chosen type that are free at one exact time, for booking the rooms a
    /// lecturer picked. <see cref="ExamTimeRequest.From"/> and <see cref="ExamTimeRequest.To"/>
    /// are ignored.
    /// </summary>
    /// <returns>
    /// Null when the exam cannot be held then at all: not a future teaching day, not a start
    /// time on the grid, or the batch or the lecturer is busy.
    /// </returns>
    public async Task<IReadOnlyList<ExamRoomCandidate>?> FreeRoomsAtAsync(
        ExamTimeRequest request,
        DateOnly date,
        TimeOnly start,
        CancellationToken cancellationToken = default)
    {
        request = request with { From = date, To = date, Days = null };
        ValidateRequest(request);

        var end = start.Add(request.Duration);
        if (!StartTimes(date.DayOfWeek, request.Duration).Contains((start, end)))
        {
            return null;
        }

        var world = await LoadAsync(request, cancellationToken);

        return world is null || !world.Dates.Contains(date)
            ? null
            : FreeRooms(request, world, date, start, end);
    }

    /// <summary>Everything the search needs, loaded once.</summary>
    private sealed record World(
        IReadOnlyList<DateOnly> Dates,
        IReadOnlyList<CatalogHall> Halls,
        ResourceFacts Facts,
        ILookup<DateOnly, ScheduledClass> Busy,
        IReadOnlyList<AvailabilityWindow> LecturerWindows,
        DateTimeOffset Now);

    private async Task<World?> LoadAsync(ExamTimeRequest request, CancellationToken ct)
    {
        var dates = await TeachingDatesAsync(request, ct);
        var labs = request.Venue == ExamVenue.ComputerLabs;
        var halls = (await catalog.GetHallsAsync(ct))
            .Where(h => h.IsComputerLab == labs)
            .ToList();

        if (dates.Count == 0 || halls.Count == 0)
        {
            return null;
        }

        var from = SriLankaTime.ToUtc(dates[0], TimeOnly.MinValue);
        var to = SriLankaTime.ToUtc(dates[^1].AddDays(1), TimeOnly.MinValue);
        var hallIds = halls.Select(h => h.HallId).ToHashSet();

        var facts = await resourceFacts.GetAsync(
            hallIds, new HashSet<Guid> { request.LecturerId }, from, to, ct);

        var excluded = request.ExcludedOccurrenceIds.ToHashSet();
        var busy = (await occurrences.GetScheduledAsync(
                new ScheduledClassQuery(
                    from, to, hallIds,
                    new HashSet<Guid> { request.LecturerId },
                    new HashSet<Guid> { request.BatchId },
                    excluded),
                ct))
            .Where(c => c.Status != OccurrenceStatus.Cancelled && !excluded.Contains(c.OccurrenceId))
            .ToLookup(c => LocalDate(c.StartsAt));

        var lecturerWindows = facts.Lecturers.TryGetValue(request.LecturerId, out var lecturer)
            ? lecturer.Availability
            : [];

        return new World(dates, halls, facts, busy, lecturerWindows, clock.GetUtcNow());
    }

    /// <summary>The free rooms at one time, or null when the batch or the lecturer cannot sit it then.</summary>
    private static List<ExamRoomCandidate>? FreeRooms(
        ExamTimeRequest request, World world, DateOnly date, TimeOnly start, TimeOnly end)
    {
        var time = new TimeRange(SriLankaTime.ToUtc(date, start), SriLankaTime.ToUtc(date, end));
        var sameDay = world.Busy[date].ToList();

        if (time.Start <= world.Now ||
            !BatchAndLecturerFree(request, time, sameDay) ||
            LecturerUnavailable(time, world.LecturerWindows))
        {
            return null;
        }

        return world.Halls
            .Where(h => world.Facts.Halls.TryGetValue(h.HallId, out var hall) &&
                        RoomFree(h.HallId, hall, time, sameDay) &&
                        !request.HeldRooms.Any(r => r.HallId == h.HallId && r.Time.Overlaps(time)))
            .Select(h => new ExamRoomCandidate(
                h.HallId, world.Facts.Halls[h.HallId].Name, h.BuildingId, h.BuildingName,
                world.Facts.Halls[h.HallId].Capacity))
            .ToList();
    }

    /// <summary>Teaching days between From and To: no holidays, study weeks or exam weeks.</summary>
    private async Task<List<DateOnly>> TeachingDatesAsync(ExamTimeRequest request, CancellationToken ct)
    {
        var dates = new List<DateOnly>();

        foreach (var day in TeachingDayRules.TeachingDays.Where(d => request.Days is null || request.Days.Contains(d)))
        {
            var classDates = await calendar.GetClassDatesAsync(
                request.SemesterId, day, Recurrence.Weekly, null, ct);

            dates.AddRange(classDates.Where(d => d >= request.From && d <= request.To));
        }

        return dates.Distinct().Order().ToList();
    }

    /// <summary>Every start time on the grid whose exam ends in time and avoids lunch and Union Hour.</summary>
    private static IEnumerable<(TimeOnly Start, TimeOnly End)> StartTimes(DayOfWeek day, TimeSpan duration)
    {
        var latestStart = LatestEnd.Add(-duration);

        for (var start = TeachingDayRules.DayStart; start <= latestStart; start = start.AddMinutes(StepMinutes))
        {
            var end = start.Add(duration);

            if (!TeachingDayRules.OverlapsLunch(start, end) &&
                !TeachingDayRules.OverlapsUnionHour(day, start, end))
            {
                yield return (start, end);
            }
        }
    }

    /// <summary>
    /// The clash check's rule with no hall: the whole batch (every group) and the lecturer
    /// must have no class that overlaps or is too close.
    /// </summary>
    private static bool BatchAndLecturerFree(ExamTimeRequest request, TimeRange time, List<ScheduledClass> sameDay)
    {
        var exam = new TimetableSlot(Guid.Empty, request.LecturerId, request.BatchId, null, false, time);

        return !sameDay.Any(c => ClassConflictRules.Find(exam, Slot(c)) is not null);
    }

    private static bool LecturerUnavailable(TimeRange time, IReadOnlyList<AvailabilityWindow> windows)
    {
        var (start, end) = OpeningHours.LocalTimes(time);

        return OpeningHours.WindowsOn(time, windows)
            .Any(w => !w.Available && w.Start < end && start < w.End);
    }

    /// <summary>The same test hall matching uses: open, not under maintenance, not booked.</summary>
    private static bool RoomFree(Guid hallId, HallFacts hall, TimeRange time, List<ScheduledClass> sameDay) =>
        !OpeningHours.IsClosed(time, hall.Availability) &&
        !hall.Maintenance.Any(m => time.Overlaps(new TimeRange(m.StartsAt, m.EndsAt))) &&
        !sameDay.Any(c => ClassConflictRules.Find(
            new TimetableSlot(hallId, Guid.Empty, Guid.Empty, null, false, time), Slot(c)) is not null);

    private static ExamTimeOption Score(
        ExamTimeRequest request, DateOnly date, TimeOnly start, TimeOnly end, ExamRoomChoice rooms)
    {
        var count = rooms.Rooms.Count;
        var labs = request.Venue == ExamVenue.ComputerLabs;
        var noun = labs ? (count == 1 ? "lab" : "labs") : (count == 1 ? "hall" : "halls");
        var otherExam = request.OtherExamDates.Contains(date);

        var day = (LatestEnd.ToTimeSpan() - TeachingDayRules.DayStart.ToTimeSpan()).TotalMinutes;
        var earliness = (int)Math.Round(
            EarlinessPoints * (1 - (start.ToTimeSpan() - TeachingDayRules.DayStart.ToTimeSpan()).TotalMinutes / day));

        var score =
            Math.Max(0, RoomPoints - PointsLostPerExtraRoom * (count - 1)) +
            (rooms.OneBuilding ? OneBuildingPoints : 0) +
            (otherExam ? 0 : NoOtherExamPoints) +
            earliness;

        return new ExamTimeOption(date, start, end, rooms, score,
        [
            $"{count} {noun} · {rooms.TotalSeats} seats",
            rooms.OneBuilding ? "One building" : "Rooms in more than one building",
            otherExam ? "The batch has another CA exam that day" : "No other CA exam for the batch that day",
        ]);
    }

    private static TimetableSlot Slot(ScheduledClass c) =>
        new(c.HallId, c.LecturerId, c.BatchId, c.GroupNumber, c.IsOnline, new TimeRange(c.StartsAt, c.EndsAt));

    private static DateOnly LocalDate(DateTimeOffset instant) =>
        DateOnly.FromDateTime(SriLankaTime.ToLocal(instant));

    private static void ValidateRequest(ExamTimeRequest request)
    {
        if (!Lengths.Contains(request.Duration))
        {
            throw new ArgumentException("A CA exam lasts 1 hour, 1 hour 30 minutes or 2 hours.", nameof(request));
        }

        if (request.Students < 1)
        {
            throw new ArgumentException("An exam needs at least one student.", nameof(request));
        }

        if (request.From > request.To)
        {
            throw new ArgumentException("The first date must not be after the last date.", nameof(request));
        }

        if (request.SeatMarginPercent is < 0 or > ExamRoomChooser.MaxMarginPercent)
        {
            throw new ArgumentException(
                $"The seat margin must be between 0 and {ExamRoomChooser.MaxMarginPercent} percent.", nameof(request));
        }

        if (request.Limit < 1)
        {
            throw new ArgumentException("The limit must be at least 1.", nameof(request));
        }
    }
}
