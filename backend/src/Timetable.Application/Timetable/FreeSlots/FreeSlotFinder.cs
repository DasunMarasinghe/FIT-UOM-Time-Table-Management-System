using Timetable.Application.Academic;
using Timetable.Application.Timetable.Clashes;
using Timetable.Domain.Timetable;

namespace Timetable.Application.Timetable.FreeSlots;

public sealed record FreeSlotRequest
{
    public required Guid SemesterId { get; init; }

    public required Guid BatchId { get; init; }

    public required Guid LecturerId { get; init; }

    /// <summary>The lab or tutorial group (1 = G1). Null means the whole batch.</summary>
    public int? GroupNumber { get; init; }

    /// <summary>When set, times when this hall is busy are left out.</summary>
    public Guid? HallId { get; init; }

    public required TimeSpan Duration { get; init; }

    public SessionType SessionType { get; init; } = SessionType.Lecture;

    /// <summary>
    /// Weekly, OddWeeks or EvenWeeks: a slot must be free on every future teaching date.
    /// Once: each date between <see cref="From"/> and <see cref="To"/> is its own candidate.
    /// </summary>
    public Recurrence Recurrence { get; init; } = Recurrence.Weekly;

    public bool IsOnline { get; init; }

    /// <summary>First and last date to search, for <see cref="Recurrence.Once"/>.</summary>
    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    public int Limit { get; init; } = 10;

    /// <summary>Only these days of the week; null for every teaching day.</summary>
    public IReadOnlyCollection<DayOfWeek>? Days { get; init; }

    /// <summary>Earliest start time, e.g. 10:00. Null = the start of the teaching day.</summary>
    public TimeOnly? EarliestStart { get; init; }

    /// <summary>Latest end time, e.g. 15:00. Null = the end of the teaching day.</summary>
    public TimeOnly? LatestEnd { get; init; }

    /// <summary>Equipment the hall must have in working order, e.g. a projector.</summary>
    public IReadOnlyCollection<Guid> RequiredEquipmentIds { get; init; } = [];

    /// <summary>Classes to ignore, e.g. the ones of a session that is being moved.</summary>
    public IReadOnlyCollection<Guid> ExcludedOccurrenceIds { get; init; } = [];
}

/// <param name="FirstDate">The first date the slot applies to.</param>
/// <param name="DateCount">How many dates the slot applies to (1 for a one-off search).</param>
/// <param name="Score">Higher is better, 0 to 100.</param>
public sealed record FreeSlot(
    DayOfWeek Day,
    TimeOnly Start,
    TimeOnly End,
    DateOnly FirstDate,
    int DateCount,
    int Score,
    IReadOnlyList<string> Reasons)
{
    /// <summary>Every date the slot applies to, first to last.</summary>
    public IReadOnlyList<DateOnly> Dates { get; init; } = [];
}

/// <summary>
/// Finds times when a batch, a lecturer (and optionally a hall) are all free, and ranks them
/// so students get the fewest gaps. Halls are not matched here: Member 4's hall matching can
/// be added when it exists.
/// </summary>
public sealed class FreeSlotFinder(
    IAcademicCalendar calendar,
    IOccurrenceReader occurrences,
    TimeProvider clock)
{
    private const int StepMinutes = 15;
    private const int NextToPoints = 70;
    private const int NearPoints = 35;
    private const int EarlinessPoints = 30;

    private static readonly DayOfWeek[] Days =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    public async Task<IReadOnlyList<FreeSlot>> FindAsync(
        FreeSlotRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateRequest(request);

        var now = clock.GetUtcNow();
        var candidates = await BuildCandidatesAsync(request, now, cancellationToken);

        if (candidates.Count == 0)
        {
            return [];
        }

        var allDates = candidates.SelectMany(c => c.Dates).ToList();
        var busy = (await occurrences.GetScheduledAsync(
                new ScheduledClassQuery(
                    SriLankaTime.ToUtc(allDates.Min(), TimeOnly.MinValue),
                    SriLankaTime.ToUtc(allDates.Max().AddDays(1), TimeOnly.MinValue),
                    request.HallId is { } hall ? new HashSet<Guid> { hall } : new HashSet<Guid>(),
                    new HashSet<Guid> { request.LecturerId },
                    new HashSet<Guid> { request.BatchId },
                    request.ExcludedOccurrenceIds.ToHashSet()),
                cancellationToken))
            .Where(c => c.Status != OccurrenceStatus.Cancelled &&
                        !request.ExcludedOccurrenceIds.Contains(c.OccurrenceId))
            .ToLookup(c => DateOnly.FromDateTime(SriLankaTime.ToLocal(c.StartsAt)));

        var results = new List<FreeSlot>();

        foreach (var candidate in candidates)
        {
            var slot = Evaluate(request, candidate, busy);
            if (slot is not null)
            {
                results.Add(slot);
            }
        }

        return results
            .OrderByDescending(s => s.Score)
            .ThenBy(s => Array.IndexOf(Days, s.Day))
            .ThenBy(s => s.Start)
            .Take(request.Limit)
            .ToList();
    }

    private sealed record Candidate(DayOfWeek Day, TimeOnly Start, TimeOnly End, IReadOnlyList<DateOnly> Dates);

    private async Task<List<Candidate>> BuildCandidatesAsync(
        FreeSlotRequest request, DateTimeOffset now, CancellationToken ct)
    {
        var candidates = new List<Candidate>();
        var once = request.Recurrence == Recurrence.Once;

        foreach (var day in Days.Where(d => request.Days is null || request.Days.Contains(d)))
        {
            var dates = await calendar.GetClassDatesAsync(
                request.SemesterId, day, once ? Recurrence.Weekly : request.Recurrence, null, ct);

            if (once)
            {
                dates = dates.Where(d => d >= request.From && d <= request.To).ToList();
            }

            if (dates.Count == 0)
            {
                continue;
            }

            var firstStart = request.EarliestStart is { } earliest && earliest > TeachingDayRules.DayStart
                ? earliest
                : TeachingDayRules.DayStart;
            var lastEnd = request.LatestEnd is { } latest && latest < TeachingDayRules.DayEnd
                ? latest
                : TeachingDayRules.DayEnd;

            for (var start = firstStart;
                 start.AddMinutes(request.Duration.TotalMinutes) <= lastEnd &&
                 start < start.AddMinutes(request.Duration.TotalMinutes);
                 start = start.AddMinutes(StepMinutes))
            {
                var end = start.AddMinutes(request.Duration.TotalMinutes);

                if (TeachingDayRules.OverlapsLunch(start, end) ||
                    TeachingDayRules.OverlapsUnionHour(day, start, end))
                {
                    continue;
                }

                // Only classes that have not started yet.
                var future = dates.Where(d => SriLankaTime.ToUtc(d, start) > now).ToList();

                if (future.Count == 0)
                {
                    continue;
                }

                if (once)
                {
                    candidates.AddRange(future.Select(d => new Candidate(day, start, end, [d])));
                }
                else
                {
                    candidates.Add(new Candidate(day, start, end, future));
                }
            }
        }

        return candidates;
    }

    private static FreeSlot? Evaluate(
        FreeSlotRequest request, Candidate candidate, ILookup<DateOnly, ScheduledClass> busy)
    {
        var points = new List<int>();
        string? reason = null;

        foreach (var date in candidate.Dates)
        {
            var time = new TimeRange(
                SriLankaTime.ToUtc(date, candidate.Start), SriLankaTime.ToUtc(date, candidate.End));

            var proposed = new TimetableSlot(
                request.HallId ?? Guid.Empty, request.LecturerId, request.BatchId,
                request.GroupNumber, request.IsOnline, time);

            var sameDay = busy[date].ToList();

            foreach (var other in sameDay)
            {
                var otherSlot = new TimetableSlot(
                    other.HallId, other.LecturerId, other.BatchId,
                    other.GroupNumber, other.IsOnline, new TimeRange(other.StartsAt, other.EndsAt));

                // With no hall chosen, the proposed hall is an empty id that no class uses,
                // so only the lecturer and batch can conflict.
                if (ClassConflictRules.Find(proposed, otherSlot) is not null)
                {
                    return null;
                }
            }

            var (score, note) = ScoreAdjacency(request, time, sameDay);
            points.Add(score);
            reason ??= note;
        }

        var earliness = (int)Math.Round(EarlinessPoints *
            (1 - (candidate.Start.ToTimeSpan() - TeachingDayRules.DayStart.ToTimeSpan()).TotalMinutes /
                 (TeachingDayRules.DayEnd.ToTimeSpan() - TeachingDayRules.DayStart.ToTimeSpan()).TotalMinutes));

        return new FreeSlot(
            candidate.Day,
            candidate.Start,
            candidate.End,
            candidate.Dates[0],
            candidate.Dates.Count,
            (int)Math.Round(points.Average()) + earliness,
            [reason!, earliness >= EarlinessPoints * 0.75 ? "Early in the day" : "Later in the day"])
        {
            Dates = candidate.Dates
        };
    }

    /// <summary>
    /// Points for sitting next to the batch's other classes that day, so students have fewer
    /// gaps: next to one (within an hour) is best, near (within two hours) is half, otherwise none.
    /// </summary>
    private static (int Points, string Reason) ScoreAdjacency(
        FreeSlotRequest request, TimeRange time, List<ScheduledClass> sameDay)
    {
        var batchClasses = sameDay
            .Where(c => c.BatchId == request.BatchId &&
                        (request.GroupNumber is null || c.GroupNumber is null || c.GroupNumber == request.GroupNumber))
            .ToList();

        if (batchClasses.Count == 0)
        {
            return (0, "The batch has no other class that day");
        }

        var nearest = batchClasses
            .Select(c => (Class: c, Before: c.EndsAt <= time.Start))
            .Select(x => (x.Class, x.Before,
                Gap: x.Before ? time.Start - x.Class.EndsAt : x.Class.StartsAt - time.End))
            .OrderBy(x => x.Gap)
            .First();

        var side = nearest.Before ? "after" : "before";

        return nearest.Gap <= TimeSpan.FromHours(1)
            ? (NextToPoints, $"Right {side} {nearest.Class.SubjectCode}")
            : nearest.Gap <= TimeSpan.FromHours(2)
                ? (NearPoints, $"Within two hours {side} {nearest.Class.SubjectCode}")
                : (0, $"Over two hours from {nearest.Class.SubjectCode}");
    }

    private static void ValidateRequest(FreeSlotRequest request)
    {
        if (request.Duration <= TimeSpan.Zero || request.Duration.TotalMinutes % StepMinutes != 0)
        {
            throw new ArgumentException(
                $"The duration must be a multiple of {StepMinutes} minutes.", nameof(request));
        }

        if (request.SessionType == SessionType.Lecture &&
            !TeachingDayRules.IsAllowedLectureLength(request.Duration))
        {
            throw new ArgumentException("A lecture must last 1 hour or 2 hours.", nameof(request));
        }

        if (request.Recurrence == Recurrence.Once && (request.From is null || request.To is null))
        {
            throw new ArgumentException("A one-off search needs a from and to date.", nameof(request));
        }

        if (request.Limit < 1)
        {
            throw new ArgumentException("The limit must be at least 1.", nameof(request));
        }

        if (request.EarliestStart is { } earliest && request.LatestEnd is { } latest && earliest >= latest)
        {
            throw new ArgumentException("The earliest start must be before the latest end.", nameof(request));
        }
    }
}
