using System.Globalization;
using Timetable.Application.Halls;
using Timetable.Domain.Timetable;

namespace Timetable.Application.Timetable.Clashes;

public sealed class ClashService(
    IOccurrenceReader occurrences,
    IResourceFacts resourceFacts,
    IWorkloadReader workload) : IClashService
{
    public async Task<ClashResult> CheckAsync(
        ClashCheckRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Classes.Count == 0)
        {
            return new ClashResult([], []);
        }

        var proposed = request.Classes
            .Select(c => new Candidate(c, new TimeRange(c.StartsAt, c.EndsAt)))
            .OrderBy(c => c.Time.Start)
            .ToList();

        var excluded = (request.ReplacedOccurrenceIds ?? [])
            .Concat(request.Classes.Where(c => c.OccurrenceId.HasValue)
                .Select(c => c.OccurrenceId!.Value))
            .ToHashSet();

        var hallIds = request.Classes.Select(c => c.HallId).ToHashSet();
        var lecturerIds = request.Classes.Select(c => c.LecturerId).ToHashSet();
        var batchIds = request.Classes.Select(c => c.BatchId).ToHashSet();

        // Widened so that classes just before and after are loaded for the gap rule.
        var from = proposed[0].Time.Start.ToUniversalTime() - TeachingDayRules.GapAfterLongClass;
        var to = proposed.Max(c => c.Time.End).ToUniversalTime() + TeachingDayRules.GapAfterLongClass;

        var saved = await occurrences.GetScheduledAsync(
            new ScheduledClassQuery(from, to, hallIds, lecturerIds, batchIds, excluded),
            cancellationToken);

        var facts = await resourceFacts.GetAsync(
            hallIds, lecturerIds, from, to, cancellationToken);

        var hardClashes = new List<HardClash>();
        var warnings = new List<ClashWarning>();

        foreach (var candidate in proposed)
        {
            CheckTeachingDay(candidate, hardClashes);
        }

        CheckAgainstSaved(proposed, saved, excluded, facts, hardClashes);
        CheckAmongProposed(proposed, facts, hardClashes);

        foreach (var candidate in proposed)
        {
            CheckHall(candidate, facts.Halls[candidate.Class.HallId], warnings);
            CheckLecturer(candidate, facts.Lecturers[candidate.Class.LecturerId], warnings);
        }

        await CheckWeeklyHoursAsync(proposed, excluded, facts, warnings, cancellationToken);

        return new ClashResult(hardClashes, warnings);
    }

    private static void CheckTeachingDay(Candidate candidate, List<HardClash> hardClashes)
    {
        var start = SriLankaTime.ToLocal(candidate.Time.Start);
        var end = SriLankaTime.ToLocal(candidate.Time.End);
        var startTime = TimeOnly.FromDateTime(start);
        var endTime = TimeOnly.FromDateTime(end);

        if (!TeachingDayRules.IsTeachingDay(start.DayOfWeek) ||
            TeachingDayRules.StartsTooEarly(startTime) ||
            start.Date != end.Date ||
            TeachingDayRules.EndsTooLate(endTime))
        {
            hardClashes.Add(new HardClash(
                HardClashType.OutsideTeachingHours,
                candidate.Class,
                $"{Describe(candidate)} is outside teaching hours: classes run Monday to " +
                $"Friday, {TeachingDayRules.DayStart:HH\\:mm}–{TeachingDayRules.DayEnd:HH\\:mm}."));
        }
        else if (TeachingDayRules.OverlapsUnionHour(start.DayOfWeek, startTime, endTime))
        {
            hardClashes.Add(new HardClash(
                HardClashType.UnionHour,
                candidate.Class,
                $"{Describe(candidate)} overlaps Guest Talk / Union Hour " +
                $"({TeachingDayRules.UnionHourStart:HH\\:mm}–{TeachingDayRules.UnionHourEnd:HH\\:mm})."));
        }
        else if (TeachingDayRules.OverlapsLunch(startTime, endTime))
        {
            hardClashes.Add(new HardClash(
                HardClashType.LunchInterval,
                candidate.Class,
                $"{Describe(candidate)} overlaps the lunch interval " +
                $"({TeachingDayRules.LunchStart:HH\\:mm}–{TeachingDayRules.LunchEnd:HH\\:mm})."));
        }
    }

    private static void CheckAgainstSaved(
        List<Candidate> proposed,
        IReadOnlyList<ScheduledClass> saved,
        HashSet<Guid> excluded,
        ResourceFacts facts,
        List<HardClash> hardClashes)
    {
        // Only classes on the same day can overlap or be too close together.
        var savedByDate = saved
            .Where(s => s.Status != OccurrenceStatus.Cancelled && !excluded.Contains(s.OccurrenceId))
            .ToLookup(s => SriLankaTime.ToLocal(s.StartsAt).Date);

        foreach (var candidate in proposed)
        {
            foreach (var other in savedByDate[SriLankaTime.ToLocal(candidate.Time.Start).Date])
            {
                var otherClass = new Slot(
                    other.SubjectCode,
                    other.HallId,
                    other.LecturerId,
                    other.BatchId,
                    other.GroupNumber,
                    other.IsOnline,
                    new TimeRange(other.StartsAt, other.EndsAt));

                AddConflicts(candidate, otherClass, other.OccurrenceId, facts, hardClashes);
            }
        }
    }

    private static void CheckAmongProposed(
        List<Candidate> proposed,
        ResourceFacts facts,
        List<HardClash> hardClashes)
    {
        // The list is sorted by start time, so each pair is checked once.
        for (var i = 0; i < proposed.Count; i++)
        {
            var latestRelevantStart = proposed[i].Time.End + TeachingDayRules.GapAfterLongClass;

            for (var j = i + 1;
                 j < proposed.Count && proposed[j].Time.Start < latestRelevantStart;
                 j++)
            {
                var other = proposed[i];
                var otherClass = new Slot(
                    other.Class.SubjectCode,
                    other.Class.HallId,
                    other.Class.LecturerId,
                    other.Class.BatchId,
                    other.Class.GroupNumber,
                    other.Class.IsOnline,
                    other.Time);

                AddConflicts(proposed[j], otherClass, null, facts, hardClashes);
            }
        }
    }

    private static void AddConflicts(
        Candidate candidate,
        Slot other,
        Guid? otherOccurrenceId,
        ResourceFacts facts,
        List<HardClash> hardClashes)
    {
        var overlaps = candidate.Time.Overlaps(other.Time);
        var eitherOnline = candidate.Class.IsOnline || other.IsOnline;

        var lacksGap =
            TeachingDayRules.LacksRequiredGap(candidate.Time, other.Time, eitherOnline) ||
            TeachingDayRules.LacksRequiredGap(other.Time, candidate.Time, eitherOnline);

        if (!overlaps && !lacksGap)
        {
            return;
        }

        var proposed = candidate.Class;
        var description = Describe(other.SubjectCode, other.Time);

        foreach (var resource in SharedResources(proposed, other))
        {
            // Only the requested halls and lecturers are in the facts, and a shared one is.
            var name = resource switch
            {
                SharedResource.Hall => facts.Halls[proposed.HallId].Name,
                SharedResource.Lecturer => facts.Lecturers[proposed.LecturerId].Name,
                _ => proposed.GroupNumber is { } group ? $"Group G{group} of the batch" : "The batch"
            };

            var (type, message) = overlaps
                ? resource switch
                {
                    SharedResource.Hall =>
                        (HardClashType.Hall, $"{name} is booked for {description}."),
                    SharedResource.Lecturer =>
                        (HardClashType.Lecturer, $"{name} is already teaching {description}."),
                    _ => (HardClashType.Batch, $"{name} already has {description}.")
                }
                : (HardClashType.GapRequired,
                    $"{name} needs a {TeachingDayRules.GapAfterLongClass.TotalMinutes:0}-minute " +
                    $"gap between this class and {description}.");

            hardClashes.Add(new HardClash(type, proposed, message, resource, otherOccurrenceId));
        }
    }

    private static IEnumerable<SharedResource> SharedResources(ProposedClass proposed, Slot other)
    {
        if (proposed.HallId == other.HallId)
        {
            yield return SharedResource.Hall;
        }

        if (proposed.LecturerId == other.LecturerId)
        {
            yield return SharedResource.Lecturer;
        }

        // Different groups of one batch can meet at the same time; a whole-batch class
        // (no group) involves every group.
        if (proposed.BatchId == other.BatchId &&
            (proposed.GroupNumber is null || other.GroupNumber is null ||
             proposed.GroupNumber == other.GroupNumber))
        {
            yield return SharedResource.Batch;
        }
    }

    private static void CheckHall(Candidate candidate, HallFacts hall, List<ClashWarning> warnings)
    {
        var proposed = candidate.Class;

        void Warn(ClashWarningType type, string message) =>
            warnings.Add(new ClashWarning(type, proposed, message));

        if (proposed.ExpectedStudents > hall.Capacity)
        {
            Warn(ClashWarningType.HallTooSmall,
                $"{hall.Name} seats {hall.Capacity}, but {proposed.ExpectedStudents} students " +
                $"are expected for {Describe(candidate)}.");
        }

        if (proposed.RequiredEquipmentIds.Any(id => !hall.EquipmentIds.Contains(id)))
        {
            Warn(ClashWarningType.MissingEquipment,
                $"{hall.Name} lacks equipment required for {Describe(candidate)}.");
        }

        if (IsClosed(candidate, hall.Availability))
        {
            Warn(ClashWarningType.HallClosed,
                $"{hall.Name} is closed during {Describe(candidate)}.");
        }

        foreach (var period in hall.Maintenance)
        {
            if (candidate.Time.Overlaps(new TimeRange(period.StartsAt, period.EndsAt)))
            {
                Warn(ClashWarningType.Maintenance,
                    $"{hall.Name} is under maintenance during {Describe(candidate)}: " +
                    $"{period.Reason}.");
            }
        }
    }

    private static void CheckLecturer(
        Candidate candidate,
        LecturerFacts lecturer,
        List<ClashWarning> warnings)
    {
        var (start, end) = LocalTimes(candidate.Time);

        var unavailable = WindowsOn(candidate, lecturer.Availability)
            .Any(w => !w.Available && w.Start < end && start < w.End);

        if (unavailable)
        {
            warnings.Add(new ClashWarning(
                ClashWarningType.LecturerUnavailable,
                candidate.Class,
                $"{lecturer.Name} is marked unavailable during {Describe(candidate)}."));
        }
    }

    /// <summary>
    /// Closed if the class overlaps an unavailable window, or the day has opening windows and
    /// none contains the whole class. A day with no windows is open.
    /// </summary>
    private static bool IsClosed(Candidate candidate, IReadOnlyList<AvailabilityWindow> windows)
    {
        var (start, end) = LocalTimes(candidate.Time);
        var today = WindowsOn(candidate, windows).ToList();
        var open = today.Where(w => w.Available).ToList();

        return today.Any(w => !w.Available && w.Start < end && start < w.End) ||
               (open.Count > 0 && !open.Any(w => w.Start <= start && end <= w.End));
    }

    private static IEnumerable<AvailabilityWindow> WindowsOn(
        Candidate candidate,
        IReadOnlyList<AvailabilityWindow> windows)
    {
        var date = LocalDate(candidate.Time);

        return windows.Where(w =>
            w.Day == date.DayOfWeek &&
            (w.EffectiveFrom is null || w.EffectiveFrom <= date) &&
            (w.EffectiveTo is null || date <= w.EffectiveTo));
    }

    private async Task CheckWeeklyHoursAsync(
        List<Candidate> proposed,
        HashSet<Guid> excluded,
        ResourceFacts facts,
        List<ClashWarning> warnings,
        CancellationToken cancellationToken)
    {
        var byLecturerWeek = proposed
            .GroupBy(c => (c.Class.LecturerId, Week: SriLankaTime.WeekStart(LocalDate(c.Time))))
            .ToList();

        var loads = await workload.GetWeeklyLoadsAsync(
            byLecturerWeek.Select(g => g.Key.LecturerId).ToHashSet(),
            byLecturerWeek.Select(g => g.Key.Week).ToHashSet(),
            excluded,
            cancellationToken);

        var loadByKey = loads.ToDictionary(l => (l.LecturerId, Week: l.WeekStart));

        foreach (var week in byLecturerWeek)
        {
            var load = loadByKey[week.Key];
            var total = load.Booked + TimeSpan.FromTicks(week.Sum(c => c.Time.Duration.Ticks));

            if (total > load.Maximum)
            {
                var name = facts.Lecturers[week.Key.LecturerId].Name;

                warnings.Add(new ClashWarning(
                    ClashWarningType.OverWeeklyHours,
                    week.First().Class,
                    string.Create(CultureInfo.InvariantCulture,
                        $"{name} would have {total.TotalHours:0.##} hours in the week of " +
                        $"{week.Key.Week:d MMM}; the limit is {load.Maximum.TotalHours:0.##}.")));
            }
        }
    }

    private static DateOnly LocalDate(TimeRange time) =>
        DateOnly.FromDateTime(SriLankaTime.ToLocal(time.Start));

    private static (TimeOnly Start, TimeOnly End) LocalTimes(TimeRange time) =>
        (TimeOnly.FromDateTime(SriLankaTime.ToLocal(time.Start)),
         TimeOnly.FromDateTime(SriLankaTime.ToLocal(time.End)));

    private static string Describe(Candidate candidate) =>
        Describe(candidate.Class.SubjectCode, candidate.Time);

    /// <summary>For example "IN2103, Wed 13 Jan, 09:15–10:15".</summary>
    private static string Describe(string subjectCode, TimeRange time)
    {
        var start = SriLankaTime.ToLocal(time.Start);
        var end = SriLankaTime.ToLocal(time.End);

        return string.Create(CultureInfo.InvariantCulture,
            $"{subjectCode}, {start:ddd d MMM}, {start:HH:mm}–{end:HH:mm}");
    }

    private sealed record Candidate(ProposedClass Class, TimeRange Time);

    private sealed record Slot(
        string SubjectCode,
        Guid HallId,
        Guid LecturerId,
        Guid BatchId,
        int? GroupNumber,
        bool IsOnline,
        TimeRange Time);
}
