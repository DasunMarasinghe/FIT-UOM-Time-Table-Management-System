using Timetable.Api.Features.Notifications;

namespace Timetable.Api.Tests.Notifications;

internal class FakeDirectory : IRecipientDirectory
{
    public Dictionary<Guid, string[]> Batches { get; } = [];
    public Dictionary<Guid, string> HallManagers { get; } = [];
    public List<string> Coordinators { get; } = [];
    public Dictionary<string, NotificationPreferences> Preferences { get; } = [];

    public Task<IReadOnlyCollection<string>> GetBatchMemberIdsAsync(
        Guid batchId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyCollection<string>>(Batches.GetValueOrDefault(batchId, []));

    public Task<string?> GetHallManagerIdAsync(
        Guid hallId, CancellationToken cancellationToken = default) =>
        Task.FromResult(HallManagers.GetValueOrDefault(hallId));

    public Task<IReadOnlyCollection<string>> GetCoordinatorIdsAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyCollection<string>>(Coordinators);

    public Task<IReadOnlyDictionary<string, NotificationPreferences>> GetPreferencesAsync(
        IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<string, NotificationPreferences>>(Preferences);
}

internal class FakeStore : INotificationStore
{
    public List<Notification> Saved { get; } = [];
    public int SaveCalls { get; private set; }

    public Task AddRangeAsync(
        IReadOnlyCollection<Notification> notifications,
        CancellationToken cancellationToken = default)
    {
        SaveCalls++;
        Saved.AddRange(notifications);
        return Task.CompletedTask;
    }
}

internal class FakeEmailQueue : IEmailQueue
{
    public List<Notification> Queued { get; } = [];

    public ValueTask EnqueueAsync(
        Notification notification, CancellationToken cancellationToken = default)
    {
        Queued.Add(notification);
        return ValueTask.CompletedTask;
    }
}
