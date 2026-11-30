using Timetable.Domain.Timetable;
using static Timetable.UnitTests.Timetable.TestData;

namespace Timetable.UnitTests.Timetable;

public class TeachingDayRulesTests
{
    [Theory]
    [InlineData("09:00", "11:00", true)]   // partly overlapping
    [InlineData("08:30", "09:00", true)]   // contained
    [InlineData("09:15", "10:15", false)]  // touching
    [InlineData("10:30", "11:30", false)]  // apart
    public void Overlap_excludes_ranges_that_only_touch(string start, string end, bool expected)
    {
        var first = new TimeRange(At("08:15"), At("09:15"));
        var second = new TimeRange(At(start), At(end));

        Assert.Equal(expected, first.Overlaps(second));
        Assert.Equal(expected, second.Overlaps(first));
    }

    [Fact]
    public void A_range_must_end_after_it_starts()
    {
        Assert.Throws<ArgumentException>(() => new TimeRange(At("09:15"), At("09:15")));
    }

    [Theory]
    [InlineData("08:15", "10:15")]
    [InlineData("10:30", "12:30")]
    [InlineData("11:30", "12:30")]
    [InlineData("13:15", "15:15")]
    public void A_lecture_within_the_rules_is_accepted(string start, string end)
    {
        var session = CreateSession(start, end);

        Assert.Equal(TimeOnly.Parse(start), session.StartTime);
    }

    [Theory]
    [InlineData("08:00", "09:00")]  // before teaching starts
    [InlineData("11:45", "12:45")]  // runs into lunch
    [InlineData("12:30", "13:30")]  // starts at lunch
    [InlineData("13:00", "14:00")]  // starts during lunch
    [InlineData("08:15", "09:45")]  // 90-minute lecture
    [InlineData("08:15", "11:15")]  // 3-hour lecture
    [InlineData("10:15", "09:15")]  // ends before it starts
    public void A_lecture_that_breaks_a_rule_is_rejected(string start, string end)
    {
        Assert.Throws<ArgumentException>(() => CreateSession(start, end));
    }

    [Theory]
    [InlineData(SessionType.Lab)]
    [InlineData(SessionType.Tutorial)]
    public void The_length_limit_applies_to_lectures_only(SessionType type)
    {
        var session = CreateSession("08:15", "11:15", type);

        Assert.Equal(type, session.SessionType);
    }

    [Fact]
    public void A_one_off_session_needs_a_date_on_its_day()
    {
        Assert.Throws<ArgumentException>(() =>
            CreateSession("08:15", "09:15", recurrence: Recurrence.Once));
        Assert.Throws<ArgumentException>(() => CreateSession(
            "08:15", "09:15", recurrence: Recurrence.Once, onceDate: Monday.AddDays(1)));

        var session = CreateSession(
            "08:15", "09:15", recurrence: Recurrence.Once, onceDate: Monday);

        Assert.Equal(Monday, session.OnceDate);
    }

    [Fact]
    public void A_repeating_session_cannot_have_a_date()
    {
        Assert.Throws<ArgumentException>(() =>
            CreateSession("08:15", "09:15", onceDate: Monday));
    }

    private static Session CreateSession(
        string start,
        string end,
        SessionType type = SessionType.Lecture,
        Recurrence recurrence = Recurrence.Weekly,
        DateOnly? onceDate = null) => new(
        Guid.NewGuid(),
        Guid.NewGuid(),
        Guid.NewGuid(),
        HallA,
        DayOfWeek.Monday,
        TimeOnly.Parse(start),
        TimeOnly.Parse(end),
        type,
        recurrence,
        onceDate: onceDate);
}
