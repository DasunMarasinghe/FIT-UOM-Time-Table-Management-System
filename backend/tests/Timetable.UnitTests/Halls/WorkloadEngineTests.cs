using Timetable.Application.Halls.Workload;
using Timetable.Domain.Timetable;

namespace Timetable.UnitTests.Halls;

public class WorkloadEngineTests
{
    private static readonly Guid It = Guid.NewGuid();
    private static readonly DateOnly Week1 = new(2027, 3, 1); // a Monday
    private static readonly DateOnly[] Weeks = [Week1, Week1.AddDays(7), Week1.AddDays(14), Week1.AddDays(21)];

    private static WorkloadLecturer Lecturer(string name = "L", int max = 10, int planned = 0, Guid? department = null) =>
        new(Guid.NewGuid(), name, department ?? It, department is null ? "IT" : "CM", "Department", max, planned);

    private static TaughtClass Class(
        WorkloadLecturer lecturer, int week, double hours,
        OccurrenceStatus status = OccurrenceStatus.Scheduled, int day = 0) =>
        new(lecturer.LecturerId, Week1.AddDays(7 * (week - 1) + day), TimeSpan.FromHours(hours), status);

    /// <summary>The same hours in each of the four teaching weeks.</summary>
    private static TaughtClass[] Weekly(WorkloadLecturer lecturer, double hours) =>
        Enumerable.Range(1, 4).Select(w => Class(lecturer, w, hours)).ToArray();

    private static LecturerWorkload One(WorkloadLecturer lecturer, params TaughtClass[] classes) =>
        Assert.Single(WorkloadEngine.Calculate([lecturer], classes, Weeks));

    private static decimal Hours(LecturerWorkload workload, int week) =>
        workload.Weeks.Single(w => w.WeekStart == Week1.AddDays(7 * (week - 1))).Hours;

    [Fact]
    public void A_cancelled_class_lowers_that_weeks_hours()
    {
        var l = Lecturer();
        var result = One(l,
            Class(l, 1, 2), Class(l, 1, 2, day: 1),
            Class(l, 2, 2), Class(l, 2, 2, OccurrenceStatus.Cancelled, day: 1));

        Assert.Equal(4, Hours(result, 1));
        Assert.Equal(2, Hours(result, 2));
    }

    [Fact]
    public void A_moved_class_still_counts_and_an_extra_class_raises_the_week()
    {
        var l = Lecturer();
        var result = One(l, Class(l, 1, 2, OccurrenceStatus.Moved), Class(l, 1, 1.5, day: 3));

        Assert.Equal(3.5m, Hours(result, 1));
        Assert.Equal(3.5m, result.BusiestWeekHours);
        Assert.Equal(Week1, result.BusiestWeek);
    }

    [Theory]
    [InlineData(8, WorkloadStatus.Ok)]
    [InlineData(9, WorkloadStatus.Near)]
    [InlineData(10, WorkloadStatus.Near)]
    [InlineData(11, WorkloadStatus.Over)]
    public void Status_follows_the_busiest_week(double busiest, WorkloadStatus status)
    {
        var l = Lecturer(max: 10);

        Assert.Equal(status, One(l, Class(l, 1, 2), Class(l, 2, busiest)).Status);
    }

    [Fact]
    public void Too_many_allocated_hours_are_over_even_without_a_timetable()
    {
        var result = One(Lecturer(max: 10, planned: 11));

        Assert.Equal(WorkloadStatus.Over, result.Status);
        Assert.Equal(110, result.LoadPercent);
        Assert.Null(result.BusiestWeek);
        Assert.Empty(result.Weeks);
    }

    [Fact]
    public void The_average_covers_every_teaching_week_including_quiet_ones()
    {
        var l = Lecturer();
        var result = One(l, Class(l, 1, 4), Class(l, 2, 4));

        Assert.Equal(2, result.AverageWeekHours); // 8 h over 4 weeks
        Assert.Equal(4, result.Weeks.Count);
    }

    [Fact]
    public void Weeks_before_the_timetable_began_are_not_averaged()
    {
        var l = Lecturer();
        var result = One(l, Class(l, 3, 4), Class(l, 4, 4));

        Assert.Equal(4, result.AverageWeekHours);
    }

    [Fact]
    public void Another_lecturers_class_shows_that_the_timetable_had_begun()
    {
        var late = Lecturer("Late");
        var early = Lecturer("Early");
        var results = WorkloadEngine.Calculate([late], [Class(early, 1, 2), Class(late, 4, 4)], Weeks);

        Assert.Equal(1, Assert.Single(results).AverageWeekHours);
    }

    [Fact]
    public void A_class_outside_the_teaching_weeks_counts_for_the_peak_but_not_the_average()
    {
        var l = Lecturer(max: 10);
        var result = One(l, [.. Weekly(l, 2), Class(l, 8, 12)]);

        Assert.Equal(2, result.AverageWeekHours);
        Assert.Equal(12, result.BusiestWeekHours);
        Assert.Equal(WorkloadStatus.Over, result.Status);
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(5, 50, true)]
    [InlineData(6, 60, false)]
    public void Under_sixty_percent_can_take_more(int planned, int percent, bool canTakeMore)
    {
        var result = One(Lecturer(max: 10, planned: planned));

        Assert.Equal(percent, result.LoadPercent);
        Assert.Equal(canTakeMore, result.CanTakeMore);
    }

    [Fact]
    public void One_week_near_the_limit_rules_out_taking_more()
    {
        var l = Lecturer(max: 10);
        var result = One(l, Class(l, 1, 10), Class(l, 4, 2));

        Assert.Equal(30, result.LoadPercent);
        Assert.False(result.CanTakeMore);
    }

    [Fact]
    public void Balance_sorts_each_department_and_measures_the_gap()
    {
        var maths = Guid.NewGuid();
        var workloads = WorkloadEngine.Calculate(
        [
            Lecturer("Light", planned: 2),
            Lecturer("Heavy", planned: 9),
            Lecturer("Alone", planned: 5, department: maths),
        ], [], Weeks);

        var departments = WorkloadEngine.Balance(workloads);

        Assert.Equal(["CM", "IT"], departments.Select(d => d.DepartmentCode));
        Assert.Equal(0, departments[0].GapPercent);
        Assert.Equal(70, departments[1].GapPercent);
        Assert.Equal(["Heavy", "Light"], departments[1].Lecturers.Select(w => w.Lecturer.Name));
        Assert.True(departments[1].Lecturers[1].CanTakeMore);
    }
}
