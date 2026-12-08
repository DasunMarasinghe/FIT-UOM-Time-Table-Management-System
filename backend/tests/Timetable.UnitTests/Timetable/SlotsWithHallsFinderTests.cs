using Timetable.Application.Academic;
using Timetable.Application.Halls.Matching;
using Timetable.Application.Timetable;
using Timetable.Application.Timetable.FreeSlots;
using Timetable.Domain.Timetable;
using Timetable.UnitTests.Halls;

namespace Timetable.UnitTests.Timetable;

public class SlotsWithHallsFinderTests
{
    private static readonly DateOnly Week1 = new(2027, 1, 4); // a Monday

    private readonly FakeHallWorld _world = new();
    private readonly Guid _batch = Guid.NewGuid();
    private readonly Guid _lecturer = Guid.NewGuid();

    private sealed class FourWeeks : IAcademicCalendar
    {
        public Task<IReadOnlyList<DateOnly>> GetClassDatesAsync(
            Guid semesterId, DayOfWeek day, Recurrence recurrence, DateOnly? onceDate = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(
                Enumerable.Range(0, 28).Select(Week1.AddDays).Where(d => d.DayOfWeek == day).ToList());
    }

    private sealed class BeforeTerm : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
    }

    private Task<IReadOnlyList<SlotWithHall>> Find(int students = 80, Guid? hall = null, int limit = 100)
    {
        var finder = new SlotsWithHallsFinder(
            new FreeSlotFinder(new FourWeeks(), _world, new BeforeTerm()),
            new HallMatcher(_world, _world, _world),
            _world);

        return finder.FindAsync(
            new FreeSlotRequest
            {
                SemesterId = Guid.NewGuid(), BatchId = _batch, LecturerId = _lecturer,
                Duration = TimeSpan.FromHours(2), HallId = hall, Limit = limit
            },
            students);
    }

    /// <summary>Someone else's class in a hall every Monday, 08:15–10:15.</summary>
    private void BookEveryMonday(Guid hall) =>
        _world.Classes.AddRange(Enumerable.Range(0, 4).Select(w => new ScheduledClass(
            Guid.NewGuid(), "CM2111", hall, Guid.NewGuid(), Guid.NewGuid(),
            SriLankaTime.ToUtc(Week1.AddDays(7 * w), new(8, 15)),
            SriLankaTime.ToUtc(Week1.AddDays(7 * w), new(10, 15)))));

    private static bool Has(IReadOnlyList<SlotWithHall> found, DayOfWeek day, int hour) =>
        found.Any(f => f.Slot.Day == day && f.Slot.Start == new TimeOnly(hour, 15));

    [Fact]
    public async Task Each_slot_gets_the_smallest_hall_that_fits()
    {
        _world.Add("H60", 60);
        var h120 = _world.Add("H120", 120);
        _world.Add("H200", 200);

        var found = await Find(students: 80, limit: 5);

        Assert.Equal(5, found.Count);
        Assert.All(found, f =>
        {
            Assert.Equal(h120, f.HallId);
            Assert.Equal("H120", f.HallName);
            Assert.Equal(40, f.SpareSeats);
        });
    }

    [Fact]
    public async Task A_slot_with_no_free_hall_is_left_out()
    {
        var only = _world.Add("H120", 120);
        BookEveryMonday(only);

        var found = await Find();

        Assert.False(Has(found, DayOfWeek.Monday, 8));
        Assert.True(Has(found, DayOfWeek.Tuesday, 8));
        Assert.True(Has(found, DayOfWeek.Monday, 13));
    }

    [Fact]
    public async Task A_second_hall_covers_the_times_the_first_is_busy()
    {
        var best = _world.Add("H100", 100);
        var bigger = _world.Add("H200", 200);
        BookEveryMonday(best);

        var found = await Find();

        Assert.Equal(bigger, found.Single(f => f.Slot.Day == DayOfWeek.Monday && f.Slot.Start == new TimeOnly(8, 15)).HallId);
        Assert.Equal(best, found.First(f => f.Slot.Day == DayOfWeek.Tuesday).HallId);
    }

    [Fact]
    public async Task No_hall_big_enough_means_no_slots()
    {
        _world.Add("H60", 60);

        Assert.Empty(await Find(students: 80));
    }

    [Fact]
    public async Task A_chosen_hall_is_reported_even_when_it_is_too_small()
    {
        var small = _world.Add("H60", 60);
        _world.Add("H200", 200);
        BookEveryMonday(small);

        var found = await Find(students: 80, hall: small);

        Assert.NotEmpty(found);
        Assert.False(Has(found, DayOfWeek.Monday, 8)); // the chosen hall is busy then
        Assert.All(found, f =>
        {
            Assert.Equal(small, f.HallId);
            Assert.Equal(-20, f.SpareSeats);
        });
    }
}
