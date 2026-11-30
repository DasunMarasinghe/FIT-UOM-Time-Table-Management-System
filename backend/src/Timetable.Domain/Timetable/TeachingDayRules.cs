namespace Timetable.Domain.Timetable;

/// <summary>
/// The university's timing rules. All times of day are Sri Lanka time.
/// </summary>
public static class TeachingDayRules
{
    /// <summary>No class may start before this time.</summary>
    public static readonly TimeOnly DayStart = new(8, 15);

    public static readonly TimeOnly LunchStart = new(12, 30);

    public static readonly TimeOnly LunchEnd = new(13, 15);

    /// <summary>A class at least this long must be followed by a gap.</summary>
    public static readonly TimeSpan LongClassLength = TimeSpan.FromHours(2);

    public static readonly TimeSpan GapAfterLongClass = TimeSpan.FromMinutes(15);

    /// <summary>The only lengths a lecture may have. Labs and tutorials are not limited.</summary>
    public static readonly IReadOnlyList<TimeSpan> LectureLengths =
        [TimeSpan.FromHours(1), TimeSpan.FromHours(2)];

    public static bool StartsTooEarly(TimeOnly start) => start < DayStart;

    public static bool OverlapsLunch(TimeOnly start, TimeOnly end) =>
        start < LunchEnd && LunchStart < end;

    public static bool IsAllowedLectureLength(TimeSpan length) => LectureLengths.Contains(length);

    public static TimeSpan RequiredGapAfter(TimeSpan classLength) =>
        classLength >= LongClassLength ? GapAfterLongClass : TimeSpan.Zero;

    /// <summary>
    /// True when <paramref name="later"/> starts after <paramref name="earlier"/> has ended,
    /// but too soon. Overlapping ranges are a clash, not a missing gap, so they return false.
    /// </summary>
    public static bool LacksRequiredGap(TimeRange earlier, TimeRange later) =>
        later.Start >= earlier.End &&
        later.Start < earlier.End + RequiredGapAfter(earlier.Duration);
}
