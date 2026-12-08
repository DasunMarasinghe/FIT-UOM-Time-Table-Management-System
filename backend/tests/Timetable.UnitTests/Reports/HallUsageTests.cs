using Timetable.Application.Halls;
using Timetable.Application.Reports;
using Timetable.Domain.Timetable;

namespace Timetable.UnitTests.Reports;

public class HallUsageTests
{
    private static readonly DateOnly Monday = new(2027, 1, 11);
    private static readonly DateOnly Thursday = new(2027, 1, 14);
    private static readonly DateOnly Saturday = new(2027, 1, 16);

    private static double Open(
        DateOnly date,
        IReadOnlyList<AvailabilityWindow>? windows = null,
        IReadOnlyList<MaintenancePeriod>? maintenance = null) =>
        HallUsage.Length(HallUsage.OpenBlocks(date, windows ?? [], maintenance ?? [])).TotalHours;

    private static MaintenancePeriod Maintenance(DateOnly from, int fromHour, DateOnly to, int toHour) =>
        new(SriLankaTime.ToUtc(from, new TimeOnly(fromHour, 0)), SriLankaTime.ToUtc(to, new TimeOnly(toHour, 0)), "Repairs");

    [Fact]
    public void A_teaching_day_is_open_outside_lunch_and_the_union_hour()
    {
        Assert.Equal(10.5, Open(Monday));
        Assert.Equal(8.5, Open(Thursday));
        Assert.Equal(0, Open(Saturday));
    }

    [Fact]
    public void Opening_and_closed_windows_limit_the_day()
    {
        var opening = new AvailabilityWindow(DayOfWeek.Monday, new(8, 0), new(12, 0), Available: true);
        var closed = new AvailabilityWindow(DayOfWeek.Monday, new(9, 15), new(10, 15), Available: false);

        Assert.Equal(3.75, Open(Monday, [opening]));         // 08:15 to 12:00
        Assert.Equal(2.75, Open(Monday, [opening, closed]));
        Assert.Equal(10.5, Open(Monday, [opening with { EffectiveFrom = Monday.AddDays(1) }])); // not in effect yet
    }

    [Fact]
    public void Maintenance_hours_are_not_open_hours()
    {
        Assert.Equal(8.5, Open(Monday, maintenance: [Maintenance(Monday, 9, Monday, 11)]));
        // Several days: the first day from 14:00, the whole middle day, the last day until 10:00.
        var long_ = Maintenance(Monday, 14, Monday.AddDays(2), 10);
        Assert.Equal(5.0, Open(Monday, maintenance: [long_]));            // 08:15-12:30 and 13:15-14:00
        Assert.Equal(0, Open(Monday.AddDays(1), maintenance: [long_]));
        Assert.Equal(8.75, Open(Monday.AddDays(2), maintenance: [long_])); // from 10:00
    }

    [Fact]
    public void Used_percent_is_booked_over_open_and_null_when_never_open()
    {
        Assert.Equal(60, HallUsage.Percent(TimeSpan.FromHours(30), TimeSpan.FromHours(50)));
        Assert.Null(HallUsage.Percent(TimeSpan.Zero, TimeSpan.Zero));
    }
}
