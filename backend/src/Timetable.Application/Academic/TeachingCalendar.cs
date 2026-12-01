using Timetable.Domain.Timetable;

namespace Timetable.Application.Academic;

/// <summary>Days with no regular classes: a holiday, break, reading week or exam period.</summary>
public sealed record NonTeachingPeriod(DateOnly StartsOn, DateOnly EndsOn)
{
    public bool Contains(DateOnly date) => StartsOn <= date && date <= EndsOn;
}

/// <summary>A teaching week, numbered from 1. Weeks with no teaching day are not numbered.</summary>
public sealed record TeachingWeek(int Number, DateOnly Monday);

/// <summary>
/// TEMPORARY until Member 2's calendar engine: works out class dates from a semester's
/// start and end dates and its non-teaching periods. Every event type counts as days off.
/// </summary>
public static class TeachingCalendar
{
    /// <summary>
    /// Walks the semester week by week from the Monday of its first week. A week whose
    /// teaching days (Monday to Friday, inside the semester) are all off is skipped, so a
    /// mid-semester break or exam week does not count towards odd and even weeks.
    /// </summary>
    public static IReadOnlyList<TeachingWeek> GetTeachingWeeks(
        DateOnly semesterStart,
        DateOnly semesterEnd,
        IReadOnlyCollection<NonTeachingPeriod> periods)
    {
        var weeks = new List<TeachingWeek>();

        for (var monday = SriLankaTime.WeekStart(semesterStart);
             monday <= semesterEnd;
             monday = monday.AddDays(7))
        {
            var hasTeachingDay = Enumerable.Range(0, 7)
                .Select(monday.AddDays)
                .Any(date => IsTeachingDay(date, semesterStart, semesterEnd, periods));

            if (hasTeachingDay)
            {
                weeks.Add(new TeachingWeek(weeks.Count + 1, monday));
            }
        }

        return weeks;
    }

    /// <summary>The dates on which a weekly slot falls, after removing days off.</summary>
    /// <exception cref="ArgumentException">A one-off date is not a teaching day.</exception>
    public static IReadOnlyList<DateOnly> GetClassDates(
        DateOnly semesterStart,
        DateOnly semesterEnd,
        IReadOnlyCollection<NonTeachingPeriod> periods,
        DayOfWeek day,
        Recurrence recurrence,
        DateOnly? onceDate = null)
    {
        if (recurrence == Recurrence.Once)
        {
            if (onceDate is not { } date ||
                !IsTeachingDay(date, semesterStart, semesterEnd, periods))
            {
                throw new ArgumentException(
                    $"{onceDate:yyyy-MM-dd} is not a teaching day in this semester.",
                    nameof(onceDate));
            }

            return [date];
        }

        return GetTeachingWeeks(semesterStart, semesterEnd, periods)
            .Where(week => recurrence switch
            {
                Recurrence.OddWeeks => week.Number % 2 == 1,
                Recurrence.EvenWeeks => week.Number % 2 == 0,
                _ => true
            })
            .Select(week => week.Monday.AddDays(((int)day + 6) % 7))
            .Where(date => IsTeachingDay(date, semesterStart, semesterEnd, periods))
            .ToList();
    }

    public static bool IsTeachingDay(
        DateOnly date,
        DateOnly semesterStart,
        DateOnly semesterEnd,
        IReadOnlyCollection<NonTeachingPeriod> periods) =>
        semesterStart <= date && date <= semesterEnd &&
        TeachingDayRules.IsTeachingDay(date.DayOfWeek) &&
        !periods.Any(p => p.Contains(date));
}
