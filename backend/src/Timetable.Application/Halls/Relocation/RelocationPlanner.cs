using Timetable.Application.Halls.Matching;
using Timetable.Application.Timetable.Clashes;
using Timetable.Application.Timetable.FreeSlots;
using Timetable.Domain.Timetable;

namespace Timetable.Application.Halls.Relocation;

/// <summary>A class that has to leave a hall which is closing.</summary>
public sealed record ClassToMove(
    Guid OccurrenceId,
    Guid SemesterId,
    Guid BatchId,
    Guid LecturerId,
    int? GroupNumber,
    bool IsOnline,
    SessionType SessionType,
    TimeRange Time,
    int SeatsNeeded);

/// <summary>Another time for a class, with the hall that would be free then.</summary>
public sealed record AlternativeTime(
    DateOnly Date,
    TimeOnly Start,
    TimeOnly End,
    HallMatch Hall,
    IReadOnlyList<string> Reasons);

/// <param name="NewHall">A hall at the same time; null when none is free.</param>
/// <param name="Alternatives">Other times, offered only when there is no new hall.</param>
public sealed record Relocation(
    ClassToMove Class,
    HallMatch? NewHall,
    IReadOnlyList<AlternativeTime> Alternatives);

/// <summary>
/// Plans where the classes of a closing hall should go. It only proposes: nothing is changed.
/// Each class gets the best-fit hall at its own time, and two classes are never sent to one
/// hall at overlapping (or too close) times. A class with no free hall is still in the plan,
/// with other times when it could be held.
/// </summary>
public sealed class RelocationPlanner(IHallMatcher halls, FreeSlotFinder freeSlots)
{
    private const int DaysToSearch = 14;
    private const int SlotsToTry = 12;
    private const int AlternativesWanted = 3;
    private const int StepMinutes = 15;

    public async Task<IReadOnlyList<Relocation>> PlanAsync(
        Guid closedHallId,
        IReadOnlyCollection<ClassToMove> classes,
        CancellationToken cancellationToken = default)
    {
        var assigned = new List<(Guid HallId, ClassToMove Class)>();
        var plan = new List<Relocation>();

        // The hardest to place go first: labs have fewer rooms to choose from, then big classes.
        var ordered = classes
            .OrderByDescending(c => c.SessionType == SessionType.Lab)
            .ThenByDescending(c => c.SeatsNeeded)
            .ThenBy(c => c.Time.Start);

        foreach (var moving in ordered)
        {
            var best = (await FindHallsAsync(closedHallId, moving, moving.Time, assigned, cancellationToken))
                .FirstOrDefault();

            if (best is not null)
            {
                assigned.Add((best.HallId, moving));
                plan.Add(new Relocation(moving, best, []));
            }
            else
            {
                plan.Add(new Relocation(moving, null, []));
            }
        }

        // Other times are searched last, so they respect every hall already given out.
        for (var i = 0; i < plan.Count; i++)
        {
            if (plan[i].NewHall is null)
            {
                plan[i] = plan[i] with
                {
                    Alternatives = await FindOtherTimesAsync(
                        closedHallId, plan[i].Class, assigned, cancellationToken)
                };
            }
        }

        return plan.OrderBy(r => r.Class.Time.Start).ToList();
    }

    private Task<IReadOnlyList<HallMatch>> FindHallsAsync(
        Guid closedHallId,
        ClassToMove moving,
        TimeRange time,
        List<(Guid HallId, ClassToMove Class)> assigned,
        CancellationToken cancellationToken)
    {
        var taken = assigned
            .Where(a => Collide(a.Class, moving.IsOnline, time))
            .Select(a => a.HallId)
            .Append(closedHallId)
            .ToHashSet();

        return halls.FindAsync(
            new HallMatchRequest
            {
                Times = [time],
                Students = moving.SeatsNeeded,
                SessionType = moving.SessionType,
                BatchId = moving.BatchId,
                ExcludedOccurrenceIds = [moving.OccurrenceId],
                ExcludedHallIds = taken
            },
            cancellationToken);
    }

    /// <summary>Whether one hall could not hold both, by the clash check's own rule.</summary>
    private static bool Collide(ClassToMove given, bool online, TimeRange time)
    {
        var hall = Guid.NewGuid();

        return ClassConflictRules.Find(
            new TimetableSlot(hall, Guid.Empty, Guid.Empty, null, given.IsOnline, given.Time),
            new TimetableSlot(hall, Guid.NewGuid(), Guid.NewGuid(), null, online, time)) is not null;
    }

    /// <summary>
    /// Times in the next two weeks when the batch and lecturer are free (Member 3's finder)
    /// and a suitable hall is too.
    /// </summary>
    private async Task<IReadOnlyList<AlternativeTime>> FindOtherTimesAsync(
        Guid closedHallId,
        ClassToMove moving,
        List<(Guid HallId, ClassToMove Class)> assigned,
        CancellationToken cancellationToken)
    {
        var length = moving.Time.Duration;

        // The finder cannot search for unusual lengths.
        if (length.TotalMinutes % StepMinutes != 0 ||
            (moving.SessionType == SessionType.Lecture && !TeachingDayRules.IsAllowedLectureLength(length)))
        {
            return [];
        }

        var date = DateOnly.FromDateTime(SriLankaTime.ToLocal(moving.Time.Start));

        var slots = await freeSlots.FindAsync(
            new FreeSlotRequest
            {
                SemesterId = moving.SemesterId,
                BatchId = moving.BatchId,
                LecturerId = moving.LecturerId,
                GroupNumber = moving.GroupNumber,
                Duration = length,
                SessionType = moving.SessionType,
                Recurrence = Recurrence.Once,
                IsOnline = moving.IsOnline,
                From = date,
                To = date.AddDays(DaysToSearch - 1),
                Limit = SlotsToTry
            },
            cancellationToken);

        var found = new List<AlternativeTime>();

        foreach (var slot in slots)
        {
            var time = new TimeRange(
                SriLankaTime.ToUtc(slot.FirstDate, slot.Start),
                SriLankaTime.ToUtc(slot.FirstDate, slot.End));

            var hall = (await FindHallsAsync(closedHallId, moving, time, assigned, cancellationToken))
                .FirstOrDefault();

            if (hall is not null)
            {
                found.Add(new AlternativeTime(slot.FirstDate, slot.Start, slot.End, hall, slot.Reasons));

                if (found.Count == AlternativesWanted)
                {
                    break;
                }
            }
        }

        return found;
    }
}
