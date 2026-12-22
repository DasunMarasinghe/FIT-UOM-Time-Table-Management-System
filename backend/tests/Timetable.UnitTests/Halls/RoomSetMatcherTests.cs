using Timetable.Application.Exams;
using Timetable.Application.Halls;
using Timetable.Application.Halls.Matching;
using Timetable.Application.Timetable;
using Timetable.Domain.Timetable;

namespace Timetable.UnitTests.Halls;

/// <summary>Matching several rooms at once, for CA exams that need more seats than one room has.</summary>
public class RoomSetMatcherTests
{
    private static readonly DateOnly Monday = new(2027, 3, 1);
    private static readonly Guid Main = Guid.NewGuid();
    private static readonly Guid Annex = Guid.NewGuid();
    private static readonly Guid Projector = Guid.NewGuid();

    private readonly FakeHallWorld _world = new();

    private static TimeRange At(string start, string end) => new(
        SriLankaTime.ToUtc(Monday, TimeOnly.Parse(start)),
        SriLankaTime.ToUtc(Monday, TimeOnly.Parse(end)));

    private ScheduledClass Book(Guid hall, string start, string end, OccurrenceStatus status = OccurrenceStatus.Scheduled)
    {
        var time = At(start, end);
        var booked = new ScheduledClass(
            Guid.NewGuid(), "IN2101", hall, Guid.NewGuid(), Guid.NewGuid(), time.Start, time.End, status);
        _world.Classes.Add(booked);
        return booked;
    }

    private static RoomSetRequest Request(
        int students = 150, bool labs = true, string start = "10:15", string end = "11:45") =>
        new() { Time = At(start, end), Students = students, ComputerLabs = labs };

    private async Task<ExamRoomChoice?> FindAsync(RoomSetRequest request) =>
        await new HallMatcher(_world, _world, _world).FindRoomsAsync(request);

    private async Task<List<string>> NamesAsync(RoomSetRequest request) =>
        (await FindAsync(request))!.Rooms.Select(r => r.Name).ToList();

    [Fact]
    public async Task The_worked_example_takes_two_large_labs_and_the_smallest_lab_that_seats_the_rest()
    {
        _world.Add("LAB1", 60, lab: true);
        _world.Add("LAB2", 60, lab: true);
        _world.Add("LAB3", 60, lab: true);
        _world.Add("AI LAB", 40, lab: true);

        var choice = await FindAsync(Request(150));

        Assert.Equal(["LAB1", "LAB2", "AI LAB"], choice!.Rooms.Select(r => r.Name));
        Assert.Equal(160, choice.TotalSeats);
        Assert.Equal(10, choice.SpareSeats);
    }

    [Fact]
    public async Task The_smallest_set_of_rooms_that_fits_is_chosen()
    {
        _world.Add("Big", 200);
        _world.Add("Medium A", 70);
        _world.Add("Medium B", 70);
        _world.Add("Small", 40);

        // One room of 200 beats two of 70 and one of 40.
        Assert.Equal(["Big"], await NamesAsync(Request(120, labs: false)));
    }

    [Fact]
    public async Task Rooms_in_one_building_come_before_rooms_spread_over_two()
    {
        _world.Add("Main 1", 60, building: Main);
        _world.Add("Main 2", 60, building: Main);
        _world.Add("Annex 1", 41, building: Annex);

        var choice = await FindAsync(Request(100, labs: false));

        Assert.Equal(["Main 1", "Main 2"], choice!.Rooms.Select(r => r.Name));
        Assert.True(choice.OneBuilding);
    }

    [Fact]
    public async Task A_room_under_maintenance_is_never_used()
    {
        var repairs = At("09:00", "13:00");
        _world.Add("Repairs", 100, lab: true,
            maintenance: [new MaintenancePeriod(repairs.Start, repairs.End, "Repairs")]);
        _world.Add("Open 1", 60, lab: true);
        _world.Add("Open 2", 60, lab: true);

        Assert.Equal(["Open 1", "Open 2"], await NamesAsync(Request(110)));
    }

    [Fact]
    public async Task A_room_whose_maintenance_starts_halfway_through_the_exam_is_not_used()
    {
        var repairs = At("11:00", "15:00");
        _world.Add("Repairs", 100, lab: true,
            maintenance: [new MaintenancePeriod(repairs.Start, repairs.End, "Repairs")]);
        _world.Add("Open", 120, lab: true);

        Assert.Equal(["Open"], await NamesAsync(Request(100)));
    }

    [Fact]
    public async Task A_room_that_is_closed_at_that_time_is_not_used()
    {
        _world.Add("Afternoons", 100, lab: true,
            open: [new AvailabilityWindow(DayOfWeek.Monday, new(13, 0), new(18, 0), true)]);
        _world.Add("All day", 120, lab: true);

        Assert.Equal(["All day"], await NamesAsync(Request(100)));
    }

    [Fact]
    public async Task A_room_booked_for_part_of_the_exam_is_not_used()
    {
        var busy = _world.Add("Busy", 100, lab: true);
        _world.Add("Free", 120, lab: true);
        Book(busy, "11:00", "12:00");

        Assert.Equal(["Free"], await NamesAsync(Request(100)));
    }

    [Fact]
    public async Task A_cancelled_class_or_one_being_moved_does_not_block_its_room()
    {
        var cancelled = _world.Add("Cancelled", 100, lab: true);
        var moving = _world.Add("Moving", 90, lab: true);
        Book(cancelled, "10:15", "11:45", OccurrenceStatus.Cancelled);
        var booked = Book(moving, "10:15", "11:45");

        Assert.Equal(["Cancelled"], await NamesAsync(Request(95)));
        Assert.Equal(["Cancelled", "Moving"],
            (await NamesAsync(Request(150) with { ExcludedOccurrenceIds = [booked.OccurrenceId] })).Order());
    }

    [Fact]
    public async Task A_class_ending_exactly_when_the_exam_starts_does_not_block_the_room()
    {
        var hall = _world.Add("Touching", 100, lab: true);
        Book(hall, "09:00", "10:00");

        Assert.Equal(["Touching"], await NamesAsync(Request(100, start: "10:15", end: "11:15")));
    }

    [Fact]
    public async Task Labs_and_lecture_halls_are_never_mixed()
    {
        _world.Add("Lab", 60, lab: true);
        _world.Add("Hall", 60);

        Assert.Equal(["Lab"], await NamesAsync(Request(50, labs: true)));
        Assert.Equal(["Hall"], await NamesAsync(Request(50, labs: false)));
        // 100 students do not fit in the one lab, and the hall may not top it up.
        Assert.Null(await FindAsync(Request(100, labs: true)));
    }

    [Fact]
    public async Task Excluded_rooms_and_missing_equipment_are_skipped()
    {
        var excluded = _world.Add("Excluded", 60, lab: true);
        _world.Add("Bare", 60, lab: true);
        _world.Add("Equipped", 60, lab: true, equipment: [Projector]);

        Assert.Equal(["Equipped"], await NamesAsync(
            Request(50) with { ExcludedHallIds = [excluded], RequiredEquipmentIds = [Projector] }));
    }

    [Fact]
    public async Task The_seat_margin_is_kept_empty_in_every_room()
    {
        _world.Add("LAB1", 60, lab: true);
        _world.Add("LAB2", 60, lab: true);
        _world.Add("LAB3", 60, lab: true);

        // 10% empty leaves 54 seats a room, so 110 students need three rooms, not two.
        var choice = await FindAsync(Request(110) with { SeatMarginPercent = 10 });

        Assert.Equal(3, choice!.Rooms.Count);
    }

    [Fact]
    public async Task Nothing_is_returned_when_the_free_rooms_together_are_too_small()
    {
        _world.Add("LAB1", 60, lab: true);
        var busy = _world.Add("LAB2", 60, lab: true);
        Book(busy, "10:15", "11:45");

        Assert.Null(await FindAsync(Request(100)));
        Assert.Null(await new HallMatcher(new FakeHallWorld(), _world, _world).FindRoomsAsync(Request(10)));
    }

    [Fact]
    public async Task A_bad_request_is_refused()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => FindAsync(Request(0)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => FindAsync(Request(50) with { SeatMarginPercent = 51 }));
    }
}
