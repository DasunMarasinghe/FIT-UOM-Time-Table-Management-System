using Timetable.Application.Exams;
using Timetable.Application.Timetable;
using Timetable.Application.Timetable.Clashes;
using Timetable.Domain.Timetable;

namespace Timetable.Application.Halls.Matching;

/// <summary>
/// Best-fit hall matching. Keeps the halls that are big enough, of the right type, have the
/// equipment in working order, are open, not under maintenance and not booked. Ranks them by
/// fewest spare seats, so large halls stay free for large batches; then the building of the
/// batch's previous class that day; then the fewest bookings that day.
/// <see cref="FindRoomsAsync"/> applies the same free-room test to several rooms at once.
/// </summary>
public sealed class HallMatcher(
    IHallCatalog catalog,
    IResourceFacts resourceFacts,
    IOccurrenceReader occurrences) : IHallMatcher
{
    public async Task<IReadOnlyList<HallMatch>> FindAsync(
        HallMatchRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Times.Count == 0)
        {
            throw new ArgumentException("Give at least one time.", nameof(request));
        }

        var halls = (await catalog.GetHallsAsync(cancellationToken)).ToDictionary(h => h.HallId);

        if (halls.Count == 0)
        {
            return [];
        }

        // Whole days, so that earlier classes are loaded for the gap rule and the building.
        var dates = request.Times.Select(t => LocalDate(t.Start)).ToHashSet();
        var from = SriLankaTime.ToUtc(dates.Min(), TimeOnly.MinValue);
        var to = SriLankaTime.ToUtc(dates.Max().AddDays(1), TimeOnly.MinValue);
        var hallIds = halls.Keys.ToHashSet();

        var facts = await resourceFacts.GetAsync(
            hallIds, new HashSet<Guid>(), from, to, cancellationToken);

        var batchIds = new HashSet<Guid>();
        if (request.BatchId is { } batch)
        {
            batchIds.Add(batch);
        }

        var excluded = request.ExcludedOccurrenceIds.ToHashSet();
        var classes = (await occurrences.GetScheduledAsync(
                new ScheduledClassQuery(from, to, hallIds, new HashSet<Guid>(), batchIds, excluded),
                cancellationToken))
            .Where(c => c.Status != OccurrenceStatus.Cancelled && !excluded.Contains(c.OccurrenceId))
            .ToList();

        var byHall = classes.ToLookup(c => c.HallId);

        var suitable = halls.Values
            .Where(h => !request.ExcludedHallIds.Contains(h.HallId))
            .Where(h => Suits(h.HallId, facts.Halls[h.HallId], request, byHall))
            .ToList();

        if (request.SessionType == SessionType.Lab)
        {
            suitable = suitable.Where(h => h.IsComputerLab).ToList();
        }
        else if (suitable.Any(h => !h.IsComputerLab))
        {
            // A computer lab is offered for a lecture only when no lecture hall fits.
            suitable = suitable.Where(h => !h.IsComputerLab).ToList();
        }

        var previousBuildings = PreviousBuildings(request, classes, halls);

        return suitable
            .Select(h =>
            {
                var hall = facts.Halls[h.HallId];

                return (
                    Match: new HallMatch(
                        h.HallId, hall.Name, h.BuildingId, h.BuildingName, h.IsComputerLab,
                        hall.Capacity, hall.Capacity - request.Students,
                        previousBuildings.Contains(h.BuildingId),
                        byHall[h.HallId].Count(c => dates.Contains(LocalDate(c.StartsAt)))),
                    // How many of the requested times follow a class in this building.
                    Nearby: previousBuildings.Count(b => b == h.BuildingId));
            })
            .OrderBy(x => x.Match.SpareSeats)
            .ThenByDescending(x => x.Nearby)
            .ThenBy(x => x.Match.BookingsThatDay)
            .ThenBy(x => x.Match.Name, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Match)
            .ToList();
    }

    public async Task<ExamRoomChoice?> FindRoomsAsync(
        RoomSetRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(request.Students, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(request.SeatMarginPercent, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(request.SeatMarginPercent, ExamRoomChooser.MaxMarginPercent);

        var halls = (await catalog.GetHallsAsync(cancellationToken))
            .Where(h => h.IsComputerLab == request.ComputerLabs && !request.ExcludedHallIds.Contains(h.HallId))
            .ToList();

        if (halls.Count == 0)
        {
            return null;
        }

        // Whole days, like FindAsync, so the gap needed after a long class is seen.
        var from = SriLankaTime.ToUtc(LocalDate(request.Time.Start), TimeOnly.MinValue);
        var to = SriLankaTime.ToUtc(LocalDate(request.Time.End).AddDays(1), TimeOnly.MinValue);
        var hallIds = halls.Select(h => h.HallId).ToHashSet();

        var facts = await resourceFacts.GetAsync(
            hallIds, new HashSet<Guid>(), from, to, cancellationToken);

        var excluded = request.ExcludedOccurrenceIds.ToHashSet();
        var byHall = (await occurrences.GetScheduledAsync(
                new ScheduledClassQuery(from, to, hallIds, new HashSet<Guid>(), new HashSet<Guid>(), excluded),
                cancellationToken))
            .Where(c => c.Status != OccurrenceStatus.Cancelled && !excluded.Contains(c.OccurrenceId))
            .ToLookup(c => c.HallId);

        var free = halls
            .Where(h => facts.Halls.TryGetValue(h.HallId, out var hall) &&
                        request.RequiredEquipmentIds.All(hall.EquipmentIds.Contains) &&
                        IsFree(h.HallId, hall, request.Time, byHall))
            .Select(h => new ExamRoomCandidate(
                h.HallId, facts.Halls[h.HallId].Name, h.BuildingId, h.BuildingName,
                facts.Halls[h.HallId].Capacity))
            .ToList();

        return ExamRoomChooser.Choose(free, request.Students, request.SeatMarginPercent);
    }

    private static bool Suits(
        Guid hallId,
        HallFacts hall,
        HallMatchRequest request,
        ILookup<Guid, ScheduledClass> byHall) =>
        hall.Capacity >= request.Students &&
        request.RequiredEquipmentIds.All(hall.EquipmentIds.Contains) &&
        request.Times.All(time => IsFree(hallId, hall, time, byHall));

    /// <summary>Open, not under maintenance and without a class that clashes at that time.</summary>
    private static bool IsFree(
        Guid hallId,
        HallFacts hall,
        TimeRange time,
        ILookup<Guid, ScheduledClass> byHall) =>
        !OpeningHours.IsClosed(time, hall.Availability) &&
        !hall.Maintenance.Any(m => time.Overlaps(new TimeRange(m.StartsAt, m.EndsAt))) &&
        !byHall[hallId].Any(c => Conflicts(hallId, time, c));

    /// <summary>
    /// The clash check's own rule, applied to the hall alone, so a suggested hall never
    /// clashes: overlaps count, and so does the gap needed after a long class.
    /// </summary>
    private static bool Conflicts(Guid hallId, TimeRange time, ScheduledClass other) =>
        ClassConflictRules.Find(
            new TimetableSlot(hallId, Guid.Empty, Guid.Empty, null, false, time),
            new TimetableSlot(
                other.HallId, other.LecturerId, other.BatchId, other.GroupNumber, other.IsOnline,
                new TimeRange(other.StartsAt, other.EndsAt))) is not null;

    /// <summary>For each requested time, the building of the batch's last class before it that day.</summary>
    private static List<Guid> PreviousBuildings(
        HallMatchRequest request,
        List<ScheduledClass> classes,
        Dictionary<Guid, CatalogHall> halls)
    {
        var buildings = new List<Guid>();

        foreach (var time in request.Times)
        {
            var previous = classes
                .Where(c => c.BatchId == request.BatchId && !c.IsOnline &&
                            c.EndsAt <= time.Start && LocalDate(c.StartsAt) == LocalDate(time.Start))
                .OrderByDescending(c => c.EndsAt)
                .FirstOrDefault();

            if (previous is not null && halls.TryGetValue(previous.HallId, out var hall))
            {
                buildings.Add(hall.BuildingId);
            }
        }

        return buildings;
    }

    private static DateOnly LocalDate(DateTimeOffset instant) =>
        DateOnly.FromDateTime(SriLankaTime.ToLocal(instant));
}
