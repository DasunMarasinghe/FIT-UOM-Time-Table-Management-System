namespace Timetable.Api.Domain.Common;

/// <summary>
/// Ranges for numbers people enter. The validators use these; the frontend has the same values in
/// src/constants/limits.ts so its inputs stop at the same place.
/// </summary>
public static class InputLimits
{
    /// <summary>Most seats, students or items: a hall's capacity, a batch's size, equipment quantity.</summary>
    public const int MaxCount = 1000;

    /// <summary>Most teaching hours in one week, for a subject, an allocation or a lecturer.</summary>
    public const int MaxWeeklyHours = 40;
}
