using Timetable.Application.Academic;
using Timetable.Domain.Timetable;

namespace Timetable.UnitTests.Timetable;

public class TeachingCalendarTests
{
    // Like B24 Semester 04: starts Monday 16 Nov 2026.
    private static readonly DateOnly Start = new(2026, 11, 16);
    private static readonly DateOnly End = new(2027, 1, 22); // Friday, 10 weeks later

    private static readonly NonTeachingPeriod Poya = new(new(2026, 11, 23), new(2026, 11, 23));
    private static readonly NonTeachingPeriod Break = new(new(2026, 12, 21), new(2027, 1, 1));

    private static IReadOnlyList<DateOnly> Dates(
        Recurrence recurrence,
        DayOfWeek day = DayOfWeek.Monday,
        params NonTeachingPeriod[] periods) =>
        TeachingCalendar.GetClassDates(Start, End, periods, day, recurrence);

    [Fact]
    public void A_weekly_class_falls_on_every_week()
    {
        var dates = Dates(Recurrence.Weekly);

        Assert.Equal(10, dates.Count);
        Assert.Equal(Start, dates[0]);
        Assert.All(dates, d => Assert.Equal(DayOfWeek.Monday, d.DayOfWeek));
    }

    [Fact]
    public void A_holiday_removes_that_date_but_keeps_its_week()
    {
        var dates = Dates(Recurrence.Weekly, DayOfWeek.Monday, Poya);

        Assert.DoesNotContain(Poya.StartsOn, dates);
        Assert.Equal(9, dates.Count);
        Assert.Contains(Poya.StartsOn.AddDays(1), Dates(Recurrence.Weekly, DayOfWeek.Tuesday, Poya));
    }

    [Fact]
    public void A_break_is_skipped_and_not_numbered()
    {
        var weeks = TeachingCalendar.GetTeachingWeeks(Start, End, [Break]);

        Assert.Equal(8, weeks.Count);
        Assert.Equal(new DateOnly(2026, 12, 14), weeks[4].Monday); // week 5
        Assert.Equal(new DateOnly(2027, 1, 4), weeks[5].Monday);   // week 6, after the break
    }

    [Fact]
    public void Odd_and_even_weeks_follow_teaching_week_numbers()
    {
        var odd = Dates(Recurrence.OddWeeks, DayOfWeek.Monday, Break);
        var even = Dates(Recurrence.EvenWeeks, DayOfWeek.Monday, Break);

        Assert.Equal(4, odd.Count);
        Assert.Equal(4, even.Count);
        Assert.Empty(odd.Intersect(even));
        Assert.Contains(new DateOnly(2027, 1, 4), even); // week 6
    }

    [Fact]
    public void A_semester_starting_mid_week_counts_its_first_partial_week()
    {
        var wednesday = Start.AddDays(2);

        var weeks = TeachingCalendar.GetTeachingWeeks(wednesday, End, []);
        var mondays = TeachingCalendar.GetClassDates(
            wednesday, End, [], DayOfWeek.Monday, Recurrence.Weekly);

        Assert.Equal(10, weeks.Count);
        Assert.Equal(9, mondays.Count); // the first Monday is before the semester
    }

    [Fact]
    public void A_one_off_class_on_a_holiday_is_refused()
    {
        Assert.Throws<ArgumentException>(() => TeachingCalendar.GetClassDates(
            Start, End, [Poya], DayOfWeek.Monday, Recurrence.Once, Poya.StartsOn));

        var date = TeachingCalendar.GetClassDates(
            Start, End, [Poya], DayOfWeek.Monday, Recurrence.Once, Start);

        Assert.Equal(Start, Assert.Single(date));
    }

    [Fact]
    public void A_one_off_class_outside_the_semester_is_refused()
    {
        Assert.Throws<ArgumentException>(() => TeachingCalendar.GetClassDates(
            Start, End, [], DayOfWeek.Monday, Recurrence.Once, End.AddDays(3)));
    }
}
