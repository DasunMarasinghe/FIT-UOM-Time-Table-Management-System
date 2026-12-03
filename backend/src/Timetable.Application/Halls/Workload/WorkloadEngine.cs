using Timetable.Domain.Timetable;

namespace Timetable.Application.Halls.Workload;

/// <param name="PlannedWeeklyHours">Hours allocated to them in the semester.</param>
public sealed record WorkloadLecturer(
    Guid LecturerId,
    string Name,
    Guid DepartmentId,
    string DepartmentCode,
    string DepartmentName,
    int MaxWeeklyHours,
    int PlannedWeeklyHours);

/// <summary>One dated class. Extra and makeup classes are classes like any other.</summary>
/// <param name="Date">The date in Sri Lanka.</param>
public sealed record TaughtClass(
    Guid LecturerId,
    DateOnly Date,
    TimeSpan Length,
    OccurrenceStatus Status = OccurrenceStatus.Scheduled);

public enum WorkloadStatus
{
    Ok,
    Near,
    Over
}

/// <param name="WeekStart">A Monday.</param>
public sealed record WeekHours(DateOnly WeekStart, decimal Hours);

/// <param name="AverageWeekHours">Over the teaching weeks the timetable covers.</param>
/// <param name="BusiestWeek">The Monday of that week; null when they have no classes.</param>
/// <param name="LoadPercent">The planned or average week, whichever is more, against the maximum.</param>
/// <param name="Status">Judged on the planned or busiest week, whichever is more.</param>
/// <param name="CanTakeMore">Under 60% loaded, with no week near the limit.</param>
public sealed record LecturerWorkload(
    WorkloadLecturer Lecturer,
    decimal AverageWeekHours,
    decimal BusiestWeekHours,
    DateOnly? BusiestWeek,
    int LoadPercent,
    WorkloadStatus Status,
    bool CanTakeMore,
    IReadOnlyList<WeekHours> Weeks);

/// <param name="Lecturers">Most loaded first.</param>
/// <param name="GapPercent">Percentage points between the most and least loaded: lower is fairer.</param>
public sealed record DepartmentBalance(
    Guid DepartmentId,
    string DepartmentCode,
    string DepartmentName,
    int GapPercent,
    IReadOnlyList<LecturerWorkload> Lecturers);

/// <summary>Shows how busy each lecturer is, from their allocations and their dated classes.</summary>
public static class WorkloadEngine
{
    private const int NearPercent = 90;
    private const int SparePercent = 60;

    /// <summary>
    /// Booked time per lecturer and week (keyed by its Monday). Cancelled classes are not
    /// counted, and weeks with nothing booked have no entry.
    /// </summary>
    public static IReadOnlyDictionary<(Guid LecturerId, DateOnly WeekStart), TimeSpan> BookedByWeek(
        IEnumerable<TaughtClass> classes) =>
        classes
            .Where(c => c.Status != OccurrenceStatus.Cancelled)
            .GroupBy(c => (c.LecturerId, SriLankaTime.WeekStart(c.Date)))
            .ToDictionary(g => g.Key, g => TimeSpan.FromTicks(g.Sum(c => c.Length.Ticks)));

    /// <param name="classes">Every class of the semester, whoever teaches it.</param>
    /// <param name="teachingWeeks">The Mondays of the semester's teaching weeks.</param>
    public static IReadOnlyList<LecturerWorkload> Calculate(
        IEnumerable<WorkloadLecturer> lecturers,
        IReadOnlyCollection<TaughtClass> classes,
        IReadOnlyList<DateOnly> teachingWeeks)
    {
        var booked = BookedByWeek(classes);
        var counted = CountedWeeks(classes, teachingWeeks);

        return lecturers.Select(l => Calculate(l, booked, counted)).ToList();
    }

    /// <summary>
    /// The teaching weeks an average is taken over: from the first week in which the semester
    /// has any class. A timetable entered part way through a semester has no earlier classes,
    /// and counting those empty weeks would make everyone look free.
    /// </summary>
    private static List<DateOnly> CountedWeeks(
        IReadOnlyCollection<TaughtClass> classes, IReadOnlyList<DateOnly> teachingWeeks)
    {
        if (classes.Count == 0)
        {
            return [];
        }

        var first = SriLankaTime.WeekStart(classes.Min(c => c.Date));

        return teachingWeeks.Where(w => w >= first).Order().ToList();
    }

    private static LecturerWorkload Calculate(
        WorkloadLecturer lecturer,
        IReadOnlyDictionary<(Guid LecturerId, DateOnly WeekStart), TimeSpan> booked,
        List<DateOnly> counted)
    {
        var mine = booked
            .Where(b => b.Key.LecturerId == lecturer.LecturerId)
            .ToDictionary(b => b.Key.WeekStart, b => (decimal)b.Value.Ticks / TimeSpan.TicksPerHour);

        // Teaching weeks, plus any other week they have a class in (a revision class, say).
        var weeks = counted.Union(mine.Keys)
            .Order()
            .Select(w => new WeekHours(w, Round(mine.GetValueOrDefault(w))))
            .ToList();

        var average = counted.Count == 0 ? 0m : counted.Sum(w => mine.GetValueOrDefault(w)) / counted.Count;
        var busiest = mine.Count == 0 ? 0m : mine.Values.Max();
        DateOnly? busiestWeek = mine.Count == 0
            ? null
            : mine.Where(w => w.Value == busiest).Min(w => w.Key);

        var maximum = (decimal)lecturer.MaxWeeklyHours;
        var typical = Math.Max(lecturer.PlannedWeeklyHours, average);
        var peak = Math.Max(lecturer.PlannedWeeklyHours, busiest);

        var status = peak > maximum ? WorkloadStatus.Over
            : peak * 100 >= maximum * NearPercent ? WorkloadStatus.Near
            : WorkloadStatus.Ok;

        return new LecturerWorkload(
            lecturer,
            Round(average),
            Round(busiest),
            busiestWeek,
            (int)Math.Round(typical * 100 / maximum, MidpointRounding.AwayFromZero),
            status,
            status == WorkloadStatus.Ok && typical * 100 < maximum * SparePercent,
            weeks);
    }

    /// <summary>The balance of work within each department, in department code order.</summary>
    public static IReadOnlyList<DepartmentBalance> Balance(IEnumerable<LecturerWorkload> workloads) =>
        workloads
            .GroupBy(w => w.Lecturer.DepartmentId)
            .Select(g =>
            {
                var ordered = g
                    .OrderByDescending(w => w.LoadPercent)
                    .ThenBy(w => w.Lecturer.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var first = ordered[0].Lecturer;

                return new DepartmentBalance(
                    g.Key,
                    first.DepartmentCode,
                    first.DepartmentName,
                    ordered[0].LoadPercent - ordered[^1].LoadPercent,
                    ordered);
            })
            .OrderBy(d => d.DepartmentCode, StringComparer.Ordinal)
            .ToList();

    private static decimal Round(decimal hours) => Math.Round(hours, 2, MidpointRounding.AwayFromZero);
}
