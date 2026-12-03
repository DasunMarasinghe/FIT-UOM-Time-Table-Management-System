using Timetable.Application.Halls;
using Timetable.Application.Halls.Matching;
using Timetable.Application.Timetable;
using Timetable.Domain.Timetable;

namespace Timetable.UnitTests.Halls;

public class HallMatcherTests
{
    private static readonly DateOnly Monday = new(2027, 3, 1);
    private static readonly Guid Main = Guid.NewGuid();
    private static readonly Guid Annex = Guid.NewGuid();
    private static readonly Guid Batch = Guid.NewGuid();
    private static readonly Guid Projector = Guid.NewGuid();

    private readonly World _world = new();

    /// <summary>The halls and classes of one test.</summary>
    private sealed class World : IHallCatalog, IResourceFacts, IOccurrenceReader
    {
        private readonly List<CatalogHall> _halls = [];
        private readonly Dictionary<Guid, HallFacts> _facts = [];
        public List<ScheduledClass> Classes { get; } = [];

        public Guid Add(
            string name, int capacity, bool lab = false, Guid? building = null, Guid[]? equipment = null,
            AvailabilityWindow[]? open = null, MaintenancePeriod[]? maintenance = null)
        {
            var id = Guid.NewGuid();
            _halls.Add(new CatalogHall(id, building ?? Main, "Building", lab));
            _facts[id] = new HallFacts(
                name, capacity, (equipment ?? []).ToHashSet(), open ?? [], maintenance ?? []);
            return id;
        }

        public Task<IReadOnlyList<CatalogHall>> GetHallsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CatalogHall>>(_halls);

        public Task<ResourceFacts> GetAsync(
            IReadOnlySet<Guid> hallIds, IReadOnlySet<Guid> lecturerIds,
            DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ResourceFacts(_facts, new Dictionary<Guid, LecturerFacts>()));

        public Task<IReadOnlyList<ScheduledClass>> GetScheduledAsync(
            ScheduledClassQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ScheduledClass>>(Classes
                .Where(c => c.StartsAt < query.To && c.EndsAt > query.From)
                .ToList());
    }

    private static TimeRange At(string start, string end, DateOnly? date = null) => new(
        SriLankaTime.ToUtc(date ?? Monday, TimeOnly.Parse(start)),
        SriLankaTime.ToUtc(date ?? Monday, TimeOnly.Parse(end)));

    private ScheduledClass Book(
        Guid hall, string start, string end, Guid? batch = null, DateOnly? date = null,
        OccurrenceStatus status = OccurrenceStatus.Scheduled)
    {
        var time = At(start, end, date);
        var booked = new ScheduledClass(
            Guid.NewGuid(), "IN2101", hall, Guid.NewGuid(), batch ?? Guid.NewGuid(), time.Start, time.End, status);
        _world.Classes.Add(booked);
        return booked;
    }

    private static HallMatchRequest Request(int students = 55, string start = "10:30", string end = "11:30") =>
        new() { Times = [At(start, end)], Students = students, BatchId = Batch };

    private async Task<List<string>> NamesAsync(HallMatchRequest request) =>
        (await new HallMatcher(_world, _world, _world).FindAsync(request)).Select(m => m.Name).ToList();

    [Fact]
    public async Task The_smallest_hall_that_fits_comes_first()
    {
        _world.Add("H200", 200);
        _world.Add("H60", 60);
        _world.Add("H120", 120);
        _world.Add("H40", 40);

        var matches = await new HallMatcher(_world, _world, _world).FindAsync(Request(55));

        Assert.Equal(["H60", "H120", "H200"], matches.Select(m => m.Name));
        Assert.Equal([5, 65, 145], matches.Select(m => m.SpareSeats));
    }

    [Fact]
    public async Task A_hall_under_maintenance_is_never_offered()
    {
        var during = At("11:00", "15:00");
        _world.Add("Closed", 60, maintenance: [new MaintenancePeriod(during.Start, during.End, "Repairs")]);
        _world.Add("Open", 200);

        Assert.Equal(["Open"], await NamesAsync(Request()));
    }

    [Fact]
    public async Task A_hall_outside_its_opening_hours_is_left_out()
    {
        _world.Add("Afternoons", 60,
            open: [new AvailabilityWindow(DayOfWeek.Monday, new(13, 0), new(18, 0), true)]);
        _world.Add("AllDay", 200);

        Assert.Equal(["AllDay"], await NamesAsync(Request()));
    }

    [Fact]
    public async Task A_booked_hall_is_left_out_unless_that_class_is_cancelled_or_being_moved()
    {
        var busy = _world.Add("Busy", 60);
        var freed = _world.Add("Cancelled", 70);
        var booked = Book(busy, "10:30", "11:30");
        Book(freed, "10:30", "11:30", status: OccurrenceStatus.Cancelled);

        Assert.Equal(["Cancelled"], await NamesAsync(Request()));
        Assert.Equal(["Busy", "Cancelled"],
            await NamesAsync(Request() with { ExcludedOccurrenceIds = [booked.OccurrenceId] }));
    }

    [Fact]
    public async Task The_gap_after_a_long_class_is_kept()
    {
        var hall = _world.Add("H", 60);
        Book(hall, "08:15", "10:15");

        Assert.Empty(await NamesAsync(Request(start: "10:15", end: "11:15")));
        Assert.Equal(["H"], await NamesAsync(Request(start: "10:30", end: "11:30")));
    }

    [Fact]
    public async Task Required_equipment_must_be_there()
    {
        _world.Add("Bare", 60);
        _world.Add("Equipped", 200, equipment: [Projector]);

        Assert.Equal(["Equipped"], await NamesAsync(Request() with { RequiredEquipmentIds = [Projector] }));
    }

    [Fact]
    public async Task A_lecture_never_gets_a_computer_lab_when_a_lecture_hall_fits()
    {
        _world.Add("Lab", 56, lab: true);
        _world.Add("Hall", 200);

        Assert.Equal(["Hall"], await NamesAsync(Request()));
    }

    [Fact]
    public async Task A_lecture_may_use_a_lab_when_no_lecture_hall_fits()
    {
        _world.Add("Lab", 60, lab: true);
        _world.Add("Small", 30);

        Assert.Equal(["Lab"], await NamesAsync(Request()));
    }

    [Fact]
    public async Task A_lab_session_only_gets_computer_labs()
    {
        _world.Add("Hall", 60);
        _world.Add("Lab", 120, lab: true);

        Assert.Equal(["Lab"], await NamesAsync(Request() with { SessionType = SessionType.Lab }));
    }

    [Fact]
    public async Task Equal_halls_prefer_the_building_the_batch_is_already_in()
    {
        var earlier = _world.Add("Earlier", 300, building: Annex);
        _world.Add("A Main", 60, building: Main);
        _world.Add("B Annex", 60, building: Annex);
        Book(earlier, "08:15", "09:15", Batch);

        var matches = await new HallMatcher(_world, _world, _world).FindAsync(Request());

        Assert.Equal("B Annex", matches[0].Name);
        Assert.True(matches[0].SameBuildingAsPreviousClass);
        Assert.False(matches[1].SameBuildingAsPreviousClass);
    }

    [Fact]
    public async Task Otherwise_the_less_booked_hall_comes_first()
    {
        var used = _world.Add("A Used", 60);
        _world.Add("B Quiet", 60);
        Book(used, "15:15", "16:15");

        var matches = await new HallMatcher(_world, _world, _world).FindAsync(Request());

        Assert.Equal(["B Quiet", "A Used"], matches.Select(m => m.Name));
        Assert.Equal(1, matches[1].BookingsThatDay);
    }

    [Fact]
    public async Task A_hall_must_be_free_on_every_date_asked_for()
    {
        var second = Monday.AddDays(7);
        var clash = _world.Add("OneWeekBusy", 60);
        _world.Add("Free", 200);
        Book(clash, "10:30", "11:30", date: second);

        var request = Request() with { Times = [At("10:30", "11:30"), At("10:30", "11:30", second)] };

        Assert.Equal(["Free"], await NamesAsync(request));
    }

    [Fact]
    public async Task Halls_already_taken_can_be_left_out()
    {
        var taken = _world.Add("Taken", 60);
        _world.Add("Next", 70);

        Assert.Equal(["Next"], await NamesAsync(Request() with { ExcludedHallIds = [taken] }));
    }
}
