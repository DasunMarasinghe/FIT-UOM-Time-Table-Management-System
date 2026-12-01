using Timetable.Application.Timetable;
using Timetable.Application.Timetable.Clashes;
using Timetable.Application.Timetable.Generation;
using Timetable.Domain.Timetable;
using static Timetable.UnitTests.Timetable.TestData;

namespace Timetable.UnitTests.Timetable;

public class GenerationTests
{
    private static readonly DateOnly[] Mondays =
        [Monday, Monday.AddDays(7), Monday.AddDays(14), Monday.AddDays(21)];

    private static readonly Dictionary<Guid, DateOnly> NoChanges = [];

    private static readonly Guid SessionId = Guid.NewGuid();

    /// <summary>After the first week's class, before the second week's.</summary>
    private static readonly DateTimeOffset Now = At("12:00", Monday.AddDays(2));

    private static Session CreateSession(
        Guid? hallId = null,
        DayOfWeek day = DayOfWeek.Monday,
        Recurrence recurrence = Recurrence.Weekly,
        DateOnly? onceDate = null) => new(
        SessionId,
        Guid.NewGuid(),
        Guid.NewGuid(),
        hallId ?? HallA,
        day,
        new TimeOnly(8, 15),
        new TimeOnly(10, 15),
        SessionType.Lecture,
        recurrence,
        onceDate: onceDate);

    private static Task<IReadOnlyList<Occurrence>> Generate(
        Session session, params DateOnly[] dates) =>
        new OccurrenceGenerator(new FakeCalendar(dates)).GenerateAsync(
            session, new SessionContext(Guid.NewGuid(), BatchA, LecturerA));

    private static Task<IReadOnlyList<Occurrence>> Saved() =>
        Generate(CreateSession(), Mondays);

    [Fact]
    public async Task Creates_one_class_for_each_calendar_date()
    {
        var classes = await Saved();

        Assert.Equal(Mondays, classes.Select(c => c.Date));
        Assert.Equal(4, classes.Select(c => c.Id).Distinct().Count());
        Assert.All(classes, c =>
        {
            Assert.Equal(SessionId, c.SessionId);
            Assert.Equal(HallA, c.HallId);
            Assert.Equal(LecturerA, c.LecturerId);
            Assert.Equal(BatchA, c.BatchId);
            Assert.Equal(OccurrenceStatus.Scheduled, c.Status);
        });
    }

    [Fact]
    public async Task Stores_sri_lanka_times_as_utc()
    {
        var first = (await Saved())[0];

        Assert.Equal(new DateTimeOffset(2027, 1, 4, 2, 45, 0, TimeSpan.Zero), first.StartsAt);
        Assert.Equal(TimeSpan.Zero, first.StartsAt.Offset);
        Assert.Equal(TimeSpan.Zero, first.EndsAt.Offset);
        Assert.Equal(TimeSpan.FromHours(2), first.EndsAt - first.StartsAt);
    }

    [Fact]
    public async Task Classes_copy_the_group_and_online_flag()
    {
        var session = new Session(
            SessionId, Guid.NewGuid(), Guid.NewGuid(), HallA, DayOfWeek.Monday,
            new TimeOnly(15, 30), new TimeOnly(17, 30), SessionType.Lab, Recurrence.Weekly,
            isOnline: true, groupNumber: 2);

        var classes = await Generate(session, Mondays);

        Assert.All(classes, c =>
        {
            Assert.Equal(2, c.GroupNumber);
            Assert.True(c.IsOnline);
        });
    }

    [Fact]
    public async Task No_dates_means_no_classes()
    {
        Assert.Empty(await Generate(CreateSession()));
    }

    [Fact]
    public async Task A_one_off_session_creates_its_single_class()
    {
        var session = CreateSession(recurrence: Recurrence.Once, onceDate: Monday);

        var classes = await Generate(session);

        Assert.Equal(Monday, Assert.Single(classes).Date);
    }

    [Fact]
    public async Task An_unchanged_session_needs_no_changes()
    {
        var saved = await Saved();
        var fresh = await Saved();

        var plan = RegenerationPlanner.Plan(saved, fresh, NoChanges, Now);

        Assert.Empty(plan.ToAdd);
        Assert.Empty(plan.ToUpdate);
        Assert.Empty(plan.ToRemove);
    }

    [Fact]
    public async Task A_hall_change_updates_future_classes_only_and_keeps_their_ids()
    {
        var saved = await Saved();
        var fresh = await Generate(CreateSession(HallB), Mondays);

        var plan = RegenerationPlanner.Plan(saved, fresh, NoChanges, Now);

        Assert.Equal(saved.Skip(1).Select(c => c.Id), plan.ToUpdate.Select(c => c.Id));
        Assert.All(plan.ToUpdate, c => Assert.Equal(HallB, c.HallId));
        Assert.Empty(plan.ToAdd);
        Assert.Empty(plan.ToRemove);
    }

    [Fact]
    public async Task A_cancelled_class_stays_cancelled()
    {
        var saved = (await Saved()).ToList();
        saved[1] = saved[1] with { Status = OccurrenceStatus.Cancelled };
        var fresh = await Generate(CreateSession(HallB), Mondays);

        var plan = RegenerationPlanner.Plan(saved, fresh, NoChanges, Now);

        Assert.Equal([saved[2].Id, saved[3].Id], plan.ToUpdate.Select(c => c.Id));
        Assert.Empty(plan.ToAdd);
        Assert.Empty(plan.ToRemove);
    }

    [Fact]
    public async Task A_moved_class_is_not_recreated_in_its_original_week()
    {
        var saved = (await Saved()).ToList();
        var originalDate = saved[1].Date;
        var newDate = Monday.AddDays(31); // a week after the last class
        saved[1] = saved[1] with
        {
            Date = newDate,
            StartsAt = At("13:15", newDate),
            EndsAt = At("15:15", newDate),
            Status = OccurrenceStatus.Moved
        };
        var changed = new Dictionary<Guid, DateOnly> { [saved[1].Id] = originalDate };

        var plan = RegenerationPlanner.Plan(saved, await Saved(), changed, Now);

        Assert.Empty(plan.ToAdd);
        Assert.Empty(plan.ToUpdate);
        Assert.Empty(plan.ToRemove);
    }

    [Fact]
    public async Task An_individually_changed_class_is_left_alone()
    {
        var saved = (await Saved()).ToList();
        saved[1] = saved[1] with { HallId = HallB };
        var changed = new Dictionary<Guid, DateOnly> { [saved[1].Id] = saved[1].Date };

        var plan = RegenerationPlanner.Plan(saved, await Saved(), changed, Now);

        Assert.Empty(plan.ToUpdate);
        Assert.Empty(plan.ToAdd);
    }

    [Fact]
    public async Task A_day_change_does_not_refill_a_cancelled_week()
    {
        var saved = (await Saved()).ToList();
        saved[1] = saved[1] with { Status = OccurrenceStatus.Cancelled };
        var tuesdays = Mondays.Select(d => d.AddDays(1)).ToArray();
        var fresh = await Generate(CreateSession(day: DayOfWeek.Tuesday), tuesdays);

        var plan = RegenerationPlanner.Plan(saved, fresh, NoChanges, Now);

        Assert.Equal(tuesdays.Skip(2), plan.ToUpdate.Select(c => c.Date));
        Assert.Empty(plan.ToAdd); // week 1 has passed and week 2 was cancelled
        Assert.Empty(plan.ToRemove);
    }

    [Fact]
    public async Task A_class_is_kept_when_its_new_day_has_already_passed_this_week()
    {
        var fridays = Mondays.Select(d => d.AddDays(4)).ToArray();
        var saved = await Generate(CreateSession(day: DayOfWeek.Friday), fridays);
        var fresh = await Saved(); // moved to Mondays
        var wednesdayOfWeek2 = At("12:00", Monday.AddDays(9));

        var plan = RegenerationPlanner.Plan(saved, fresh, NoChanges, wednesdayOfWeek2);

        // Week 1 is history. Week 2's Friday class stays. Weeks 3 and 4 move to Monday.
        Assert.Equal([saved[2].Id, saved[3].Id], plan.ToUpdate.Select(c => c.Id));
        Assert.Empty(plan.ToRemove);
        Assert.Empty(plan.ToAdd);
    }

    [Fact]
    public async Task Dates_leaving_the_pattern_are_removed_and_new_future_dates_added()
    {
        var saved = await Generate(CreateSession(), Mondays[1], Mondays[2]);
        var fresh = await Generate(CreateSession(), Mondays[0], Mondays[1], Mondays[3]);

        var plan = RegenerationPlanner.Plan(saved, fresh, NoChanges, Now);

        Assert.Equal(saved[1].Id, Assert.Single(plan.ToRemove).Id);
        Assert.Equal(Mondays[3], Assert.Single(plan.ToAdd).Date); // week 1 is already past
        Assert.Empty(plan.ToUpdate);
    }

    [Fact]
    public async Task Generated_classes_can_be_checked_for_clashes()
    {
        var classes = await Saved();
        var reader = new FakeOccurrenceReader();
        reader.Classes.Add(TestData.Saved("09:15", "10:15", Mondays[2]));
        var clashes = new ClashService(reader, new FakeResourceFacts(), new FakeWorkload());

        var result = await clashes.CheckAsync(new ClashCheckRequest(classes
            .Select(c => new ProposedClass
            {
                SubjectCode = "IN2101",
                HallId = c.HallId,
                LecturerId = c.LecturerId,
                BatchId = c.BatchId,
                StartsAt = c.StartsAt,
                EndsAt = c.EndsAt
            })
            .ToList()));

        Assert.Equal(3, result.HardClashes.Count);
        Assert.All(result.HardClashes, c =>
            Assert.Equal(Mondays[2], DateOnly.FromDateTime(
                SriLankaTime.ToLocal(c.Proposed.StartsAt))));
    }
}
