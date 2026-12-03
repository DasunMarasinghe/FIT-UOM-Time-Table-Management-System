using Timetable.Application.Academic;
using Timetable.Application.Halls.Matching;
using Timetable.Application.Halls.Relocation;
using Timetable.Application.Timetable;
using Timetable.Application.Timetable.FreeSlots;
using Timetable.Domain.Timetable;

namespace Timetable.UnitTests.Halls;

public class RelocationPlannerTests
{
    private static readonly DateOnly Monday = new(2027, 3, 1);

    private readonly FakeHallWorld _world = new();
    private readonly Guid _closed;

    public RelocationPlannerTests() => _closed = _world.Add("Closed", 200);

    /// <summary>Teaching on every weekday of the two weeks from <see cref="Monday"/>.</summary>
    private sealed class TwoWeeks : IAcademicCalendar
    {
        public Task<IReadOnlyList<DateOnly>> GetClassDatesAsync(
            Guid semesterId, DayOfWeek day, Recurrence recurrence, DateOnly? onceDate = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(
                Enumerable.Range(0, 14).Select(Monday.AddDays).Where(d => d.DayOfWeek == day).ToList());
    }

    private sealed class BeforeTerm : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
    }

    private static TimeRange At(string start, string end, DateOnly? date = null) => new(
        SriLankaTime.ToUtc(date ?? Monday, TimeOnly.Parse(start)),
        SriLankaTime.ToUtc(date ?? Monday, TimeOnly.Parse(end)));

    private static ClassToMove Class(
        int seats = 50, string start = "08:15", string end = "10:15", DateOnly? date = null,
        SessionType type = SessionType.Lecture) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, false, type,
            At(start, end, date), seats);

    private Task<IReadOnlyList<Relocation>> PlanAsync(params ClassToMove[] classes)
    {
        var planner = new RelocationPlanner(
            new HallMatcher(_world, _world, _world),
            new FreeSlotFinder(new TwoWeeks(), _world, new BeforeTerm()));

        return planner.PlanAsync(_closed, classes);
    }

    [Fact]
    public async Task Two_classes_at_the_same_time_get_two_different_halls()
    {
        _world.Add("H60", 60);
        _world.Add("H120", 120);

        var plan = await PlanAsync(Class(), Class());

        Assert.Equal(["H120", "H60"], plan.Select(r => r.NewHall!.Name).Order());
    }

    [Fact]
    public async Task Classes_at_separate_times_can_share_a_hall()
    {
        _world.Add("H60", 60);

        var plan = await PlanAsync(Class(), Class(date: Monday.AddDays(1)));

        Assert.All(plan, r => Assert.Equal("H60", r.NewHall?.Name));
    }

    [Fact]
    public async Task The_closing_hall_is_never_offered()
    {
        var plan = await PlanAsync(Class());

        Assert.Null(Assert.Single(plan).NewHall);
    }

    [Fact]
    public async Task The_gap_after_a_long_class_applies_between_moved_classes()
    {
        _world.Add("Small", 60);
        _world.Add("Large", 120);

        var plan = await PlanAsync(Class(start: "08:15", end: "10:15"), Class(start: "10:15", end: "11:15"));

        Assert.NotEqual(plan[0].NewHall!.HallId, plan[1].NewHall!.HallId);
    }

    [Fact]
    public async Task A_class_with_no_free_hall_is_reported_with_other_times()
    {
        var only = _world.Add("Only", 60);

        var plan = await PlanAsync(Class(), Class());

        Assert.Equal(2, plan.Count);
        var unplaced = Assert.Single(plan, r => r.NewHall is null);
        Assert.Equal(3, unplaced.Alternatives.Count);
        Assert.All(unplaced.Alternatives, a =>
        {
            Assert.Equal(only, a.Hall.HallId);
            Assert.True(a.Date > Monday || a.Start >= new TimeOnly(10, 30), "must avoid the moved class");
        });
    }

    [Fact]
    public async Task A_class_too_big_for_every_hall_is_still_in_the_plan()
    {
        _world.Add("H60", 60);

        var result = Assert.Single(await PlanAsync(Class(seats: 500)));

        Assert.Null(result.NewHall);
        Assert.Empty(result.Alternatives);
    }

    [Fact]
    public async Task Labs_are_placed_before_other_classes()
    {
        _world.Add("Lab", 60, lab: true);
        var lab = Class(seats: 40, type: SessionType.Lab);

        // The bigger lecture could fall back to the lab, but the lab class has nowhere else.
        var plan = await PlanAsync(Class(seats: 55), lab);

        Assert.Equal("Lab", plan.Single(r => r.Class.OccurrenceId == lab.OccurrenceId).NewHall?.Name);
    }

    [Fact]
    public async Task The_larger_class_gets_the_only_hall_that_holds_it()
    {
        _world.Add("H120", 120);
        _world.Add("H60", 60);

        var plan = await PlanAsync(Class(seats: 40), Class(seats: 100));

        Assert.Equal("H120", plan.Single(r => r.Class.SeatsNeeded == 100).NewHall?.Name);
        Assert.Equal("H60", plan.Single(r => r.Class.SeatsNeeded == 40).NewHall?.Name);
    }
}
