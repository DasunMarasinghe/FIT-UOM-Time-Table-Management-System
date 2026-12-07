using Timetable.Domain.Timetable;

namespace Timetable.Application.Halls;

/// <summary>
/// How weekly availability windows apply to one class, shared by the clash check and hall
/// matching so they always agree.
/// </summary>
public static class OpeningHours
{
    /// <summary>
    /// Closed if the class overlaps an unavailable window, or the day has opening windows and
    /// none contains the whole class. A day with no windows is open.
    /// </summary>
    public static bool IsClosed(TimeRange time, IReadOnlyList<AvailabilityWindow> windows)
    {
        var (start, end) = LocalTimes(time);
        var today = WindowsOn(time, windows).ToList();
        var open = today.Where(w => w.Available).ToList();

        return today.Any(w => !w.Available && w.Start < end && start < w.End) ||
               (open.Count > 0 && !open.Any(w => w.Start <= start && end <= w.End));
    }

    /// <summary>The windows in effect on the class's day, in Sri Lanka time.</summary>
    public static IEnumerable<AvailabilityWindow> WindowsOn(
        TimeRange time,
        IReadOnlyList<AvailabilityWindow> windows)
    {
        var date = DateOnly.FromDateTime(SriLankaTime.ToLocal(time.Start));

        return windows.Where(w =>
            w.Day == date.DayOfWeek &&
            (w.EffectiveFrom is null || w.EffectiveFrom <= date) &&
            (w.EffectiveTo is null || date <= w.EffectiveTo));
    }

    /// <summary>The class's start and end as times of day in Sri Lanka.</summary>
    public static (TimeOnly Start, TimeOnly End) LocalTimes(TimeRange time) =>
        (TimeOnly.FromDateTime(SriLankaTime.ToLocal(time.Start)),
         TimeOnly.FromDateTime(SriLankaTime.ToLocal(time.End)));
}
