using Timetable.Application.Academic;
using Timetable.Application.Exams;
using Timetable.Application.Halls;
using Timetable.Application.Halls.Matching;
using Timetable.Application.Timetable;
using Timetable.Domain.Timetable;

namespace Timetable.UnitTests.Exams;

public class ExamTimeFinderTests
{
    private static readonly DateOnly Monday = new(2027, 1, 4);
    private static readonly DateOnly Tuesday = Monday.AddDays(1);
    private static readonly DateOnly Thursday = Monday.AddDays(3);
    private static readonly Guid Annex = Guid.NewGuid();
    private static readonly Guid Main = Guid.NewGuid();
    private static readonly Guid Batch = Guid.NewGuid();
    private static readonly Guid Lecturer = Guid.NewGuid();

    private readonly World _world = new();

    /// <summary>One week of teaching days (Mon 4 – Fri 8 Jan 2027) less any holidays, and the rooms and classes of one test.</summary>
    private sealed class World : IAcademicCalendar, IHallCatalog, IResourceFacts, IOccurrenceReader
    {
        public HashSet<DateOnly> Holidays { get; } = [];
        public List<CatalogHall> Halls { get; } = [];
        public Dictionary<Guid, HallFacts> Facts { get; } = [];
        public List<AvailabilityWindow> LecturerWindows { get; } = [];
        public List<ScheduledClass> Classes { get; } = [];

        public Task<IReadOnlyList<DateOnly>> GetClassDatesAsync(
            Guid semesterId, DayOfWeek day, Recurrence recurrence, DateOnly? onceDate = null,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(Enumerable.Range(0, 5)
                .Select(i => Monday.AddDays(i))
                .Where(d => d.DayOfWeek == day && !Holidays.Contains(d))
                .ToList());

        public Task<IReadOnlyList<CatalogHall>> GetHallsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CatalogHall>>(Halls);

        public Task<ResourceFacts> GetAsync(
            IReadOnlySet<Guid> hallIds, IReadOnlySet<Guid> lecturerIds,
            DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ResourceFacts(
                Facts,
                new Dictionary<Guid, LecturerFacts> { [Lecturer] = new("Dr. Test", LecturerWindows) }));

        public Task<IReadOnlyList<ScheduledClass>> GetScheduledAsync(
            ScheduledClassQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ScheduledClass>>(Classes
                .Where(c => c.StartsAt < query.To && c.EndsAt > query.From)
                .ToList());
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static DateTimeOffset At(DateOnly date, string time) => SriLankaTime.ToUtc(date, TimeOnly.Parse(time));

    private Guid Lab(string name, int capacity, Guid? building = null, MaintenancePeriod[]? maintenance = null) =>
        AddHall(name, capacity, lab: true, building, maintenance);

    private Guid Hall(string name, int capacity) => AddHall(name, capacity, lab: false, Main, null);

    private Guid AddHall(string name, int capacity, bool lab, Guid? building, MaintenancePeriod[]? maintenance)
    {
        var id = Guid.NewGuid();
        _world.Halls.Add(new CatalogHall(id, building ?? Annex, "Building", lab));
        _world.Facts[id] = new HallFacts(name, capacity, new HashSet<Guid>(), [], maintenance ?? []);
        return id;
    }

    private void Class(DateOnly date, string start, string end, Guid? hall = null, Guid? lecturer = null,
        Guid? batch = null, int? group = null) =>
        _world.Classes.Add(new ScheduledClass(
            Guid.NewGuid(), "IN2111", hall ?? Guid.NewGuid(), lecturer ?? Guid.NewGuid(), batch ?? Guid.NewGuid(),
            At(date, start), At(date, end), GroupNumber: group));

    private Task<IReadOnlyList<ExamTimeOption>> Find(
        int students = 50,
        int minutes = 90,
        ExamVenue venue = ExamVenue.ComputerLabs,
        DateOnly? from = null,
        DateOnly? to = null,
        DayOfWeek[]? days = null,
        int margin = 0,
        DateOnly[]? otherExams = null,
        DateTimeOffset? now = null,
        int limit = 1000) =>
        new ExamTimeFinder(_world, _world, _world, _world, new FixedClock(now ?? At(Monday, "00:00")))
            .FindAsync(new ExamTimeRequest
            {
                SemesterId = Guid.NewGuid(),
                BatchId = Batch,
                LecturerId = Lecturer,
                Students = students,
                Duration = TimeSpan.FromMinutes(minutes),
                Venue = venue,
                From = from ?? Monday,
                To = to ?? Monday.AddDays(4),
                Days = days,
                SeatMarginPercent = margin,
                OtherExamDates = (otherExams ?? []).ToHashSet(),
                Limit = limit,
            });

    private static List<string> Starts(IEnumerable<ExamTimeOption> options, DateOnly date) =>
        options.Where(o => o.Date == date).Select(o => o.Start.ToString("HH:mm")).ToList();

    [Fact]
    public async Task Exams_start_every_30_minutes_from_0815_end_by_1700_and_avoid_lunch()
    {
        Lab("LAB2", 60);

        var options = await Find(minutes: 60, days: [DayOfWeek.Monday]);

        Assert.Equal(
            ["08:15", "08:45", "09:15", "09:45", "10:15", "10:45", "11:15", "13:15", "13:45",
             "14:15", "14:45", "15:15", "15:45"],
            Starts(options, Monday).Order());
    }

    [Fact]
    public async Task No_time_overlaps_Thursday_Union_Hour()
    {
        Lab("LAB2", 60);

        var options = await Find(minutes: 60, days: [DayOfWeek.Thursday]);

        Assert.DoesNotContain(options, o => o.Start < new TimeOnly(12, 30) && new TimeOnly(10, 30) < o.End);
        Assert.Contains(options, o => o.Start == new TimeOnly(9, 15));
    }

    [Fact]
    public async Task No_time_is_offered_while_the_batch_has_a_class()
    {
        Lab("LAB2", 60);
        Class(Monday, "10:15", "12:15", batch: Batch);

        var starts = Starts(await Find(minutes: 60, days: [DayOfWeek.Monday]), Monday);

        Assert.DoesNotContain(starts, s => string.CompareOrdinal(s, "09:15") > 0 && string.CompareOrdinal(s, "12:15") < 0);
        Assert.Contains("09:15", starts);
    }

    [Fact]
    public async Task A_class_for_one_group_of_the_batch_also_blocks_the_exam()
    {
        Lab("LAB2", 60);
        // A long lab for group 2 only; the 15-minute gap after it lasts until 15:00.
        Class(Monday, "08:15", "14:45", batch: Batch, group: 2);

        var starts = Starts(await Find(minutes: 60, days: [DayOfWeek.Monday]), Monday);

        Assert.Equal(["15:15", "15:45"], starts.Order());
    }

    [Fact]
    public async Task An_exam_may_start_as_soon_as_a_short_class_ends()
    {
        Lab("LAB2", 60);
        Class(Monday, "08:15", "09:15", batch: Batch);

        Assert.Contains("09:15", Starts(await Find(days: [DayOfWeek.Monday]), Monday));
    }

    [Fact]
    public async Task A_two_hour_class_needs_the_usual_gap_before_the_exam()
    {
        Lab("LAB2", 60);
        Class(Monday, "08:15", "10:15", batch: Batch);

        var starts = Starts(await Find(days: [DayOfWeek.Monday]), Monday);

        Assert.DoesNotContain("10:15", starts);
        Assert.Contains("10:45", starts);
    }

    [Fact]
    public async Task No_time_is_offered_while_the_lecturer_teaches_or_is_unavailable()
    {
        Lab("LAB2", 60);
        Class(Monday, "08:15", "12:15", lecturer: Lecturer);
        _world.LecturerWindows.Add(new AvailabilityWindow(DayOfWeek.Monday, new(13, 0), new(19, 30), Available: false));

        Assert.Empty(await Find(days: [DayOfWeek.Monday]));
    }

    [Fact]
    public async Task No_time_is_offered_on_a_holiday()
    {
        Lab("LAB2", 60);
        _world.Holidays.Add(Tuesday);

        var options = await Find();

        Assert.DoesNotContain(options, o => o.Date == Tuesday);
        Assert.Contains(options, o => o.Date == Monday);
    }

    [Fact]
    public async Task Only_dates_in_the_search_range_are_offered()
    {
        Lab("LAB2", 60);

        var options = await Find(from: Tuesday, to: Thursday);

        Assert.All(options, o => Assert.InRange(o.Date, Tuesday, Thursday));
    }

    [Fact]
    public async Task Times_that_have_already_started_are_not_offered()
    {
        Lab("LAB2", 60);

        var options = await Find(days: [DayOfWeek.Monday], now: At(Monday, "12:00"));

        Assert.All(options, o => Assert.True(o.Start > new TimeOnly(12, 0)));
    }

    [Fact]
    public async Task Only_rooms_of_the_chosen_type_are_used()
    {
        Lab("LAB2", 60);
        Hall("Main Hall", 200);

        var labs = await Find(students: 100, venue: ExamVenue.ComputerLabs);
        var halls = await Find(students: 100, venue: ExamVenue.LectureHalls);

        Assert.Empty(labs);
        Assert.All(halls, o => Assert.Equal(["Main Hall"], o.Rooms.Rooms.Select(r => r.Name)));
    }

    [Fact]
    public async Task Booked_rooms_and_rooms_under_maintenance_are_not_used()
    {
        var booked = Lab("LAB2", 60);
        Lab("LAB3", 60, maintenance: [new MaintenancePeriod(At(Monday, "08:00"), At(Monday, "18:00"), "Repairs")]);
        Lab("AI LAB", 40);
        Class(Monday, "08:15", "17:00", hall: booked);

        var options = await Find(students: 40, days: [DayOfWeek.Monday]);

        Assert.NotEmpty(options);
        Assert.All(options, o => Assert.Equal(["AI LAB"], o.Rooms.Rooms.Select(r => r.Name)));
    }

    [Fact]
    public async Task The_batch_is_split_across_rooms_when_no_room_is_large_enough()
    {
        Lab("LAB2", 60);
        Lab("LAB3", 60);
        Lab("LAB4", 60);
        Lab("AI LAB", 40);

        var best = (await Find(students: 150, limit: 1)).Single();

        Assert.Equal(["LAB2", "LAB3", "AI LAB"], best.Rooms.Rooms.Select(r => r.Name));
        Assert.Equal(160, best.Rooms.TotalSeats);
        Assert.Equal("3 labs · 160 seats", best.Reasons[0]);
    }

    [Fact]
    public async Task Nothing_is_offered_when_the_rooms_cannot_seat_the_batch()
    {
        Lab("LAB2", 60);
        Lab("LAB3", 60);

        Assert.Empty(await Find(students: 110, margin: 10));
    }

    [Fact]
    public async Task Fewer_rooms_rank_first()
    {
        var big = Lab("LAB1", 120);
        Lab("LAB2", 60);
        Lab("LAB3", 60);
        // LAB1 is busy on Monday morning, so Monday morning needs two labs.
        Class(Monday, "08:15", "12:15", hall: big);

        var best = (await Find(students: 110, days: [DayOfWeek.Monday], limit: 1)).Single();

        Assert.Equal(["LAB1"], best.Rooms.Rooms.Select(r => r.Name));
        Assert.Equal(new TimeOnly(13, 15), best.Start);
    }

    [Fact]
    public async Task A_day_with_another_exam_for_the_batch_ranks_lower()
    {
        Lab("LAB2", 60);

        var options = await Find(days: [DayOfWeek.Monday, DayOfWeek.Tuesday], otherExams: [Monday]);

        Assert.Equal(Tuesday, options[0].Date);
        Assert.True(options.First(o => o.Date == Tuesday).Score > options.First(o => o.Date == Monday).Score);
    }

    [Fact]
    public async Task Earlier_times_rank_first_and_the_best_ten_are_returned_by_default()
    {
        Lab("LAB2", 60);

        var options = await new ExamTimeFinder(_world, _world, _world, _world, new FixedClock(At(Monday, "00:00")))
            .FindAsync(new ExamTimeRequest
            {
                SemesterId = Guid.NewGuid(), BatchId = Batch, LecturerId = Lecturer, Students = 50,
                Duration = TimeSpan.FromMinutes(60), From = Monday, To = Monday.AddDays(4),
                Venue = ExamVenue.ComputerLabs,
            });

        Assert.Equal(10, options.Count);
        Assert.Equal((Monday, new TimeOnly(8, 15)), (options[0].Date, options[0].Start));
    }

    [Fact]
    public async Task Every_room_of_another_exam_is_busy()
    {
        var second = Lab("LAB2", 60);
        Lab("AI LAB", 40);
        // Another batch's exam in two rooms: each room is its own class, tagged with that exam.
        var otherExam = Guid.NewGuid();
        foreach (var room in new[] { Lab("LAB1", 60), second })
        {
            _world.Classes.Add(new ScheduledClass(
                Guid.NewGuid(), "IN2102", room, Guid.NewGuid(), Guid.NewGuid(),
                At(Monday, "08:00"), At(Monday, "18:00"), ExamBookingId: otherExam));
        }

        var options = await new ExamTimeFinder(_world, _world, _world, _world, new FixedClock(At(Monday, "00:00")))
            .FindAsync(Request(students: 50) with { Limit = 1000 });

        // Only LAB1 and LAB2 seat 50, and both are booked all Monday by the other exam.
        Assert.DoesNotContain(options, o => o.Date == Monday);
        Assert.Contains(options, o => o.Date == Tuesday && o.Rooms.Rooms.Single().Name is "LAB1" or "LAB2");
    }

    [Fact]
    public async Task Free_rooms_at_one_time_leave_out_booked_rooms()
    {
        var booked = Lab("LAB2", 60);
        Lab("LAB3", 60);
        Class(Monday, "10:15", "11:15", hall: booked);

        var rooms = await FreeRoomsAt(Monday, "10:15");

        Assert.Equal(["LAB3"], rooms!.Select(r => r.Name));
    }

    [Fact]
    public async Task No_free_rooms_when_the_batch_is_busy_the_day_is_off_or_the_time_is_off_the_grid()
    {
        Lab("LAB2", 60);
        Class(Monday, "10:15", "11:15", batch: Batch);
        _world.Holidays.Add(Tuesday);

        Assert.Null(await FreeRoomsAt(Monday, "10:15"));
        Assert.Null(await FreeRoomsAt(Tuesday, "08:15"));
        Assert.Null(await FreeRoomsAt(Monday.AddDays(2), "08:30"));
        Assert.NotNull(await FreeRoomsAt(Monday.AddDays(2), "08:15"));
    }

    private static ExamTimeRequest Request(int students = 50, int minutes = 90) => new()
    {
        SemesterId = Guid.NewGuid(), BatchId = Batch, LecturerId = Lecturer, Students = students,
        Duration = TimeSpan.FromMinutes(minutes), From = Monday, To = Monday.AddDays(4),
        Venue = ExamVenue.ComputerLabs,
    };

    private Task<IReadOnlyList<ExamRoomCandidate>?> FreeRoomsAt(DateOnly date, string start) =>
        new ExamTimeFinder(_world, _world, _world, _world, new FixedClock(At(Monday, "00:00")))
            .FreeRoomsAtAsync(Request(minutes: 60), date, TimeOnly.Parse(start));

    [Theory]
    [InlineData(45)]
    [InlineData(150)]
    public async Task Only_the_three_exam_lengths_are_allowed(int minutes)
    {
        Lab("LAB2", 60);

        await Assert.ThrowsAsync<ArgumentException>(() => Find(minutes: minutes));
    }
}
