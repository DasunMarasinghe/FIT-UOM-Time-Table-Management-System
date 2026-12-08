using Timetable.Api.Features.Notifications;

namespace Timetable.Api.Tests.Notifications;

public class NotificationServiceTests
{
    private static readonly Guid Batch = Guid.NewGuid();
    private static readonly Guid OldHall = Guid.NewGuid();
    private static readonly Guid NewHall = Guid.NewGuid();

    private readonly FakeDirectory _directory = new();
    private readonly FakeStore _store = new();
    private readonly FakeEmailQueue _emails = new();
    private readonly NotificationService _service;

    public NotificationServiceTests()
    {
        _directory.Batches[Batch] = ["student", "rep"];
        _directory.HallManagers[OldHall] = "old-manager";
        _directory.HallManagers[NewHall] = "new-manager";
        _directory.Coordinators.Add("coordinator");
        _service = new NotificationService(_directory, _store, _emails, TimeProvider.System);
    }

    private static NotificationEvent ClassChange(string actor = "coordinator") => new()
    {
        Kind = NotificationKind.ClassChanged,
        Title = "Class moved",
        Body = "IN2101 on Mon 12 Jan, 08:00, moved to Hall 02",
        ActorId = actor,
        LecturerId = "lecturer",
        BatchId = Batch,
        OldHallId = OldHall,
        NewHallId = NewHall
    };

    private static NotificationEvent Request(NotificationKind kind) => new()
    {
        Kind = kind,
        Title = "Class request",
        Body = "Makeup class for IN2101",
        ActorId = "coordinator",
        RequesterId = "rep",
        LecturerId = "lecturer",
        BatchId = Batch,
        ApproverIds = ["approver"]
    };

    private IEnumerable<string> Notified => _store.Saved.Select(n => n.UserId).Order();

    [Fact]
    public async Task Class_change_reaches_lecturer_batch_and_both_hall_managers()
    {
        await _service.NotifyAsync(ClassChange());

        Assert.Equal(
            ["lecturer", "new-manager", "old-manager", "rep", "student"], Notified);
        Assert.Equal(1, _store.SaveCalls);
        Assert.Equal(5, _emails.Queued.Count);
    }

    [Fact]
    public async Task Person_in_two_roles_gets_one_notice()
    {
        _directory.HallManagers[OldHall] = "student";

        await _service.NotifyAsync(ClassChange());

        Assert.Single(_store.Saved, n => n.UserId == "student");
    }

    [Fact]
    public async Task One_manager_of_both_halls_gets_one_notice()
    {
        _directory.HallManagers[NewHall] = "old-manager";

        await _service.NotifyAsync(ClassChange());

        Assert.Single(_store.Saved, n => n.UserId == "old-manager");
    }

    [Fact]
    public async Task Coordinator_is_told_when_the_lecturer_made_the_change()
    {
        await _service.NotifyAsync(ClassChange(actor: "lecturer"));

        Assert.Contains("coordinator", Notified);
        Assert.DoesNotContain("lecturer", Notified);
    }

    [Fact]
    public async Task Coordinators_are_not_told_when_someone_else_made_the_change()
    {
        _directory.Coordinators.Add("second-coordinator");

        await _service.NotifyAsync(ClassChange());

        Assert.DoesNotContain("second-coordinator", Notified);
    }

    [Fact]
    public async Task Actor_is_not_notified()
    {
        await _service.NotifyAsync(ClassChange(actor: "student"));

        Assert.DoesNotContain("student", Notified);
    }

    [Fact]
    public async Task Email_off_keeps_the_in_app_notice()
    {
        _directory.Preferences["student"] = new(EmailEnabled: false);

        await _service.NotifyAsync(ClassChange());

        Assert.Contains("student", Notified);
        Assert.DoesNotContain(_emails.Queued, n => n.UserId == "student");
    }

    [Fact]
    public async Task Muted_category_gets_nothing()
    {
        _directory.Preferences["student"] = new(TimetableChanges: false);

        await _service.NotifyAsync(ClassChange());

        Assert.DoesNotContain("student", Notified);
        Assert.DoesNotContain(_emails.Queued, n => n.UserId == "student");
    }

    [Theory]
    [InlineData(NotificationKind.RequestSubmitted, new[] { "approver" })]
    [InlineData(NotificationKind.RequestApproved, new[] { "lecturer", "rep", "student" })]
    [InlineData(NotificationKind.RequestRejected, new[] { "rep" })]
    [InlineData(NotificationKind.RequestNeedsNewTime, new[] { "rep" })]
    public async Task Request_events_reach_their_own_recipients(
        NotificationKind kind, string[] expected)
    {
        await _service.NotifyAsync(Request(kind));

        Assert.Equal(expected, Notified);
    }

    [Fact]
    public async Task Muting_request_decisions_blocks_request_notices()
    {
        _directory.Preferences["rep"] = new(RequestDecisions: false);

        await _service.NotifyAsync(Request(NotificationKind.RequestRejected));

        Assert.Empty(_store.Saved);
    }

    [Fact]
    public async Task Nobody_to_notify_saves_and_queues_nothing()
    {
        await _service.NotifyAsync(
            Request(NotificationKind.RequestRejected) with { ActorId = "rep" });

        Assert.Equal(0, _store.SaveCalls);
        Assert.Empty(_emails.Queued);
    }
}
