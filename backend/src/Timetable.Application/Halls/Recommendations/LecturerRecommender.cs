using System.Globalization;
using Timetable.Domain.Timetable;

namespace Timetable.Application.Halls.Recommendations;

/// <summary>The subject a lecturer is wanted for.</summary>
public sealed record SubjectToTeach(string Code, Guid DepartmentId, int WeeklyHours);

/// <param name="PastSemesters">Earlier semesters in which they taught this subject.</param>
/// <param name="CurrentWeeklyHours">Hours already allocated to them in the semester.</param>
/// <param name="Availability">Their weekly windows; empty means nothing has been recorded.</param>
public sealed record LecturerCandidate(
    Guid LecturerId,
    string Name,
    Guid DepartmentId,
    string DepartmentCode,
    int PastSemesters,
    int CurrentWeeklyHours,
    int MaxWeeklyHours,
    IReadOnlyList<AvailabilityWindow> Availability);

/// <param name="OverLimit">True when taking the subject would pass their weekly maximum.</param>
/// <param name="Reason">One line explaining the score.</param>
/// <param name="Warning">Set only when <paramref name="OverLimit"/>.</param>
public sealed record LecturerSuggestion(
    LecturerCandidate Lecturer,
    int DepartmentPoints,
    int ExperiencePoints,
    int AvailabilityPoints,
    int CapacityPoints,
    bool OverLimit,
    string Reason,
    string? Warning)
{
    /// <summary>0 to 100.</summary>
    public int Score => DepartmentPoints + ExperiencePoints + AvailabilityPoints + CapacityPoints;

    public int FreeWeeklyHours => Math.Max(0, Lecturer.MaxWeeklyHours - Lecturer.CurrentWeeklyHours);
}

/// <summary>
/// Ranks lecturers for a subject (FR-08). Each gets up to 100 points: department 30,
/// experience 25, availability 25 and spare capacity 20. Lecturers who would pass their weekly
/// limit are listed after everyone else, with a warning.
/// </summary>
public static class LecturerRecommender
{
    public const int DepartmentMaximum = 30;
    public const int ExperienceMaximum = 25;
    public const int AvailabilityMaximum = 25;
    public const int CapacityMaximum = 20;

    /// <summary>Shorter free gaps are too small to hold a class.</summary>
    private static readonly TimeSpan ShortestUsefulBlock = TimeSpan.FromHours(1);

    public static IReadOnlyList<LecturerSuggestion> Rank(
        SubjectToTeach subject,
        IEnumerable<LecturerCandidate> candidates)
    {
        if (subject.WeeklyHours <= 0)
        {
            throw new ArgumentException("A subject must have weekly hours.", nameof(subject));
        }

        return candidates
            .Select(c => Score(subject, c))
            .OrderBy(s => s.OverLimit)
            .ThenByDescending(s => s.Score)
            .ThenByDescending(s => s.FreeWeeklyHours)
            .ThenBy(s => s.Lecturer.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static LecturerSuggestion Score(SubjectToTeach subject, LecturerCandidate lecturer)
    {
        var sameDepartment = lecturer.DepartmentId == subject.DepartmentId;
        var free = Math.Max(0, lecturer.MaxWeeklyHours - lecturer.CurrentWeeklyHours);
        var availableHours = AvailableTeachingTime(lecturer.Availability).TotalHours;
        var newTotal = lecturer.CurrentWeeklyHours + subject.WeeklyHours;
        var overLimit = newTotal > lecturer.MaxWeeklyHours;

        var reasons = new List<string>
        {
            sameDepartment ? "same department" : $"from {lecturer.DepartmentCode}",
            Experience(subject.Code, lecturer.PastSemesters)
        };

        if (availableHours < subject.WeeklyHours)
        {
            reasons.Add(string.Create(CultureInfo.InvariantCulture,
                $"available for only {availableHours:0.##} of {subject.WeeklyHours} h"));
        }

        reasons.Add($"{free} h free");

        return new LecturerSuggestion(
            lecturer,
            sameDepartment ? DepartmentMaximum : 0,
            lecturer.PastSemesters switch { <= 0 => 0, 1 => 8, 2 => 17, _ => ExperienceMaximum },
            Share(AvailabilityMaximum, availableHours, subject.WeeklyHours),
            Share(CapacityMaximum, free, subject.WeeklyHours),
            overLimit,
            string.Join(", ", reasons),
            overLimit
                ? $"Would have {newTotal} hours a week; the limit is {lecturer.MaxWeeklyHours}."
                : null);
    }

    private static string Experience(string code, int pastSemesters) => pastSemesters switch
    {
        <= 0 => $"new to {code}",
        1 => $"taught {code} once",
        2 => $"taught {code} twice",
        _ => $"taught {code} {pastSemesters} times"
    };

    /// <summary>The part of <paramref name="maximum"/> earned by having some of the hours needed.</summary>
    private static int Share(int maximum, double have, int needed) =>
        (int)Math.Round(maximum * Math.Min(1, have / needed), MidpointRounding.AwayFromZero);

    /// <summary>
    /// Teaching time in a week (Monday to Friday, without lunch and the Union Hour) that the
    /// lecturer can use, counting only free blocks of an hour or more. A lecturer who lists any
    /// "available" window can teach only inside such windows; otherwise the whole week counts.
    /// "Unavailable" windows are always taken out.
    /// </summary>
    public static TimeSpan AvailableTeachingTime(IReadOnlyList<AvailabilityWindow> windows)
    {
        var onlyListedTimes = windows.Any(w => w.Available);
        var total = TimeSpan.Zero;

        foreach (var day in TeachingDayRules.TeachingDays)
        {
            var today = windows.Where(w => w.Day == day).ToList();

            var open = onlyListedTimes
                ? Merge(today.Where(w => w.Available).Select(w => (w.Start, w.End)))
                : [(TeachingDayRules.DayStart, TeachingDayRules.DayEnd)];

            var blocked = today.Where(w => !w.Available).Select(w => (w.Start, w.End))
                .Append((TeachingDayRules.LunchStart, TeachingDayRules.LunchEnd))
                .ToList();

            if (day == TeachingDayRules.UnionHourDay)
            {
                blocked.Add((TeachingDayRules.UnionHourStart, TeachingDayRules.UnionHourEnd));
            }

            foreach (var (start, end) in open)
            {
                var from = Later(start, TeachingDayRules.DayStart);
                var to = Earlier(end, TeachingDayRules.DayEnd);

                foreach (var (blockStart, blockEnd) in Merge(blocked))
                {
                    if (blockEnd <= from || blockStart >= to)
                    {
                        continue;
                    }

                    total += Useful(from, blockStart);
                    from = blockEnd;
                }

                total += Useful(from, to);
            }
        }

        return total;
    }

    private static TimeSpan Useful(TimeOnly from, TimeOnly to) =>
        to > from && to - from >= ShortestUsefulBlock ? to - from : TimeSpan.Zero;

    /// <summary>Sorted by start, with overlapping and touching ranges joined.</summary>
    private static List<(TimeOnly Start, TimeOnly End)> Merge(IEnumerable<(TimeOnly Start, TimeOnly End)> ranges)
    {
        var merged = new List<(TimeOnly Start, TimeOnly End)>();

        foreach (var range in ranges.OrderBy(r => r.Start))
        {
            if (merged.Count > 0 && range.Start <= merged[^1].End)
            {
                merged[^1] = (merged[^1].Start, Later(merged[^1].End, range.End));
            }
            else
            {
                merged.Add(range);
            }
        }

        return merged;
    }

    private static TimeOnly Later(TimeOnly a, TimeOnly b) => a > b ? a : b;

    private static TimeOnly Earlier(TimeOnly a, TimeOnly b) => a < b ? a : b;
}
