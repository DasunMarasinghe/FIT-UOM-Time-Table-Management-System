using Timetable.Application.Academic;
using Timetable.Application.Halls;
using Timetable.Application.Halls.Matching;
using Timetable.Application.Timetable;
using Timetable.Application.Timetable.Clashes;
using Timetable.Application.Timetable.FreeSlots;
using Timetable.Application.Timetable.Problems;
using Timetable.Domain.Timetable;

namespace Timetable.UnitTests.Timetable;

public class ProblemTests
{
    private static readonly DateOnly Week1 = new(2027, 1, 4); // a Monday
    private static readonly Guid Batch = Guid.NewGuid();
    private static readonly Guid LecturerA = Guid.NewGuid();
    private static readonly Guid LecturerB = Guid.NewGuid();

    private readonly World _world = new();
    private readonly Guid _h1;
    private readonly Guid _h2;
    private readonly Guid _small;

    public ProblemTests()
    {
        _h1 = _world.AddHall("Hall 1", 100);
        _h2 = _world.AddHall("Hall 2", 100);
        _small = _world.AddHall("Small Room", 30);
        _world.Lecturers[LecturerA] = new LecturerFacts("Dr. A", []);
        _world.Lecturers[LecturerB] = new LecturerFacts("Dr. B", []);
    }

    /// <summary>Halls, lecturers, classes, workload and four teaching weeks for one test.</summary>
    private sealed class World : IHallCatalog, IResourceFacts, IOccurrenceReader, IWorkloadReader, IAcademicCalendar
    {
        private readonly List<CatalogHall> _catalog = [];
        public Dictionary<Guid, HallFacts> Halls { get; } = [];
        public Dictionary<Guid, LecturerFacts> Lecturers { get; } = [];
        public List<ScheduledClass> Classes { get; } = [];
        public TimeSpan MaxWeeklyHours { get; set; } = TimeSpan.FromHours(40);

        public Guid AddHall(string name, int capacity)
        {
            var id = Guid.NewGuid();
            _catalog.Add(new CatalogHall(id, Guid.Empty, "Main", false));
            Halls[id] = new HallFacts(name, capacity, new HashSet<Guid>(), [], []);
            return id;
        }

        public Task<IReadOnlyList<CatalogHall>> GetHallsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CatalogHall>>(_catalog);

        public Task<ResourceFacts> GetAsync(IReadOnlySet<Guid> hallIds, IReadOnlySet<Guid> lecturerIds,
            DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ResourceFacts(Halls, Lecturers));

        public Task<IReadOnlyList<ScheduledClass>> GetScheduledAsync(
            ScheduledClassQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ScheduledClass>>(Classes
                .Where(c => c.StartsAt < query.To && c.EndsAt > query.From)
                .Where(c => !query.ExcludedOccurrenceIds.Contains(c.OccurrenceId))
                .Where(c => query.HallIds.Contains(c.HallId) || query.LecturerIds.Contains(c.LecturerId) ||
                            query.BatchIds.Contains(c.BatchId))
                .ToList());

        public Task<IReadOnlyList<LecturerWeekLoad>> GetWeeklyLoadsAsync(IReadOnlySet<Guid> lecturerIds,
            IReadOnlySet<DateOnly> weekStarts, IReadOnlySet<Guid> excludedOccurrenceIds,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<LecturerWeekLoad>>(
                (from l in lecturerIds
                 from w in weekStarts
                 select new LecturerWeekLoad(l, w, TimeSpan.Zero, MaxWeeklyHours)).ToList());

        public Task<IReadOnlyList<DateOnly>> GetClassDatesAsync(Guid semesterId, DayOfWeek day,
            Recurrence recurrence, DateOnly? onceDate = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(
                Enumerable.Range(0, 28).Select(Week1.AddDays).Where(d => d.DayOfWeek == day).ToList());
    }

    private sealed class BeforeTerm : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
    }

    private ClashService Clashes => new(_world, _world, _world);

    private TimetableProblemScanner Scanner => new(Clashes);

    private ClashFixPlanner Planner => new(
        new HallMatcher(_world, _world, _world),
        new FreeSlotFinder(_world, _world, new BeforeTerm()),
        Clashes);

    /// <summary>A weekly session over the four weeks, saved in the world.</summary>
    private ProblemSession Session(
        Guid hall, string start = "08:15", string end = "10:15", DayOfWeek day = DayOfWeek.Monday,
        Guid? lecturer = null, int students = 80, string subject = "IN2101")
    {
        var sessionId = Guid.NewGuid();
        var classes = Enumerable.Range(0, 4)
            .Select(w => Week1.AddDays(7 * w + ((int)day + 6) % 7))
            .Select(date => new ScannedClass(sessionId, date, new ProposedClass
            {
                SubjectCode = subject,
                HallId = hall,
                LecturerId = lecturer ?? LecturerA,
                BatchId = Batch,
                StartsAt = SriLankaTime.ToUtc(date, TimeOnly.Parse(start)),
                EndsAt = SriLankaTime.ToUtc(date, TimeOnly.Parse(end)),
                ExpectedStudents = students,
                OccurrenceId = Guid.NewGuid()
            }))
            .ToList();

        _world.Classes.AddRange(classes.Select(c => new ScheduledClass(
            c.Class.OccurrenceId!.Value, subject, hall, c.Class.LecturerId, Batch,
            c.Class.StartsAt, c.Class.EndsAt)));

        return new ProblemSession
        {
            SessionId = sessionId, SemesterId = Guid.NewGuid(), BatchId = Batch,
            LecturerId = lecturer ?? LecturerA, HallId = hall, SessionType = SessionType.Lecture,
            Recurrence = Recurrence.Weekly, Day = day, Start = TimeOnly.Parse(start), End = TimeOnly.Parse(end),
            Students = students, SubjectCode = subject, FutureClasses = classes
        };
    }

    private Task<IReadOnlyList<TimetableProblem>> Scan(params ProblemSession[] sessions) =>
        Scanner.ScanAsync(
            sessions.SelectMany(s => s.FutureClasses).ToList(),
            sessions.Select(s => new ScannedSession(s.SessionId, s.FutureClasses.Count)).ToList());

    [Fact]
    public async Task A_clean_timetable_has_no_problems()
    {
        Assert.Empty(await Scan(Session(_h1), Session(_h2, "13:15", "15:15", lecturer: LecturerB)));
    }

    [Fact]
    public async Task Maintenance_on_one_date_is_a_warning_for_that_class_only()
    {
        var session = Session(_h1);
        var week2 = Week1.AddDays(7);
        _world.Halls[_h1] = _world.Halls[_h1] with
        {
            Maintenance = [new MaintenancePeriod(
                SriLankaTime.ToUtc(week2, new(7, 0)), SriLankaTime.ToUtc(week2, new(12, 0)), "Roof repair")]
        };

        var problem = Assert.Single(await Scan(session));

        Assert.Equal("MAINTENANCE", problem.Code);
        Assert.Equal(ProblemSeverity.Warning, problem.Severity);
        Assert.Equal([week2], problem.Dates);
        Assert.False(problem.AffectsEveryDate);
        Assert.Equal($"{session.SessionId}-MAINTENANCE", problem.Id);

        var plan = await Planner.PlanAsync(problem, session);
        var fix = Assert.Single(plan.Fixes);
        Assert.Equal(FixKind.OneClass, fix.Kind);
        Assert.True(fix.ApplyNow);
        Assert.Equal(week2, fix.Date);
        Assert.Equal(session.Start, fix.Start);
        Assert.NotEqual(_h1, fix.HallId);
        Assert.NotNull(plan.Note);
    }

    [Fact]
    public async Task A_hall_too_small_on_every_date_offers_another_hall_first()
    {
        var session = Session(_small);

        var problem = Assert.Single(await Scan(session));
        Assert.Equal("HALL_TOO_SMALL", problem.Code);
        Assert.True(problem.AffectsEveryDate);

        var plan = await Planner.PlanAsync(problem, session);

        Assert.Equal(FixKind.OtherHall, plan.Fixes[0].Kind);
        Assert.True(plan.Fixes[0].ApplyNow);
        Assert.Contains(plan.Fixes[0].HallId, new[] { _h1, _h2 });
        Assert.Equal(Enumerable.Range(1, plan.Fixes.Count), plan.Fixes.Select(f => f.Rank));
        Assert.Equal(plan.Fixes.Select(f => f.Kind).Order(), plan.Fixes.Select(f => f.Kind));
        Assert.All(plan.Fixes, f => Assert.NotEqual(_small, f.HallId));
        Assert.Null(plan.Note);
    }

    [Fact]
    public async Task An_unavailable_lecturer_gets_only_new_times_the_same_day_first()
    {
        var session = Session(_h1);
        _world.Lecturers[LecturerA] = new LecturerFacts("Dr. A",
            [new AvailabilityWindow(DayOfWeek.Monday, new(8, 0), new(12, 30), false)]);

        var problem = Assert.Single(await Scan(session));
        Assert.Equal("LECTURER_UNAVAILABLE", problem.Code);
        Assert.True(problem.AffectsEveryDate);

        var plan = await Planner.PlanAsync(problem, session);

        Assert.NotEmpty(plan.Fixes);
        Assert.DoesNotContain(plan.Fixes, f => f.Kind == FixKind.OtherHall);
        Assert.Equal(FixKind.OtherTimeSameDay, plan.Fixes[0].Kind);
        Assert.Equal(DayOfWeek.Monday, plan.Fixes[0].Day);
        Assert.True(plan.Fixes[0].Start >= new TimeOnly(13, 15));
        Assert.Equal(_h1, plan.Fixes[0].HallId); // the session keeps its hall when it can
        Assert.Contains(plan.Fixes, f => f.Kind == FixKind.OtherDay);
    }

    [Fact]
    public async Task Fixes_that_would_still_have_the_problem_are_dropped()
    {
        var session = Session(_h1);
        _world.Lecturers[LecturerA] = new LecturerFacts("Dr. A",
            Enum.GetValues<DayOfWeek>().Select(d => new AvailabilityWindow(d, new(8, 0), new(20, 0), false)).ToList());

        var problem = Assert.Single(await Scan(session));
        var plan = await Planner.PlanAsync(problem, session);

        Assert.Empty(plan.Fixes);
        Assert.Equal("No free hall or time was found that removes this problem.", plan.Note);
    }

    [Fact]
    public async Task Two_saved_classes_without_the_gap_give_one_blocking_problem()
    {
        var first = Session(_h1);
        var second = Session(_h2, "10:15", "11:15", lecturer: LecturerB, subject: "IN2111");

        var problem = Assert.Single(await Scan(first, second));

        Assert.Equal("GAP_REQUIRED", problem.Code);
        Assert.Equal(ProblemSeverity.Blocking, problem.Severity);
        Assert.Equal(second.SessionId, problem.SessionId);
        Assert.True(problem.AffectsEveryDate);
        Assert.Equal(4, problem.Dates.Count);
    }

    [Fact]
    public async Task A_session_with_no_classes_is_blocking()
    {
        var empty = Guid.NewGuid();

        var problems = await Scanner.ScanAsync([], [new ScannedSession(empty, 0)]);

        var problem = Assert.Single(problems);
        Assert.Equal(TimetableProblemScanner.NoClasses, problem.Code);
        Assert.Equal(ProblemSeverity.Blocking, problem.Severity);
        Assert.Equal(empty, problem.SessionId);
    }

    [Fact]
    public async Task Too_many_weekly_hours_offers_no_move_but_explains()
    {
        _world.MaxWeeklyHours = TimeSpan.FromHours(1);
        var session = Session(_h1);

        var problem = Assert.Single(await Scan(session));
        Assert.Equal("OVER_WEEKLY_HOURS", problem.Code);

        var plan = await Planner.PlanAsync(problem, session);

        Assert.Empty(plan.Fixes);
        Assert.Contains("another lecturer", plan.Note);
    }

    [Fact]
    public async Task Blocking_problems_come_before_warnings()
    {
        var gapFirst = Session(_h1);
        var gapSecond = Session(_small, "10:15", "11:15", lecturer: LecturerB);

        var problems = await Scan(gapFirst, gapSecond);

        Assert.Equal(["GAP_REQUIRED", "HALL_TOO_SMALL"], problems.Select(p => p.Code));
    }

    [Theory]
    [InlineData("HALL_TOO_SMALL")]
    [InlineData("NO_CLASSES")]
    public void Problem_ids_round_trip(string code)
    {
        var session = Guid.NewGuid();
        var id = TimetableProblemScanner.ProblemId(session, code);

        Assert.True(TimetableProblemScanner.TryParseProblemId(id, out var parsedSession, out var parsedCode));
        Assert.Equal(session, parsedSession);
        Assert.Equal(code, parsedCode);
        Assert.False(TimetableProblemScanner.TryParseProblemId("not-an-id", out _, out _));
    }

    [Fact]
    public void Warning_codes_match_the_api()
    {
        Assert.Equal("HALL_TOO_SMALL", TimetableProblemScanner.WarningCode(ClashWarningType.HallTooSmall));
        Assert.Equal("OVER_WEEKLY_HOURS", TimetableProblemScanner.WarningCode(ClashWarningType.OverWeeklyHours));
    }
}
