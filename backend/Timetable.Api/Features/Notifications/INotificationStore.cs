namespace Timetable.Api.Features.Notifications;

public interface INotificationStore
{
    /// <summary>Saves all notices in one operation.</summary>
    Task AddRangeAsync(
        IReadOnlyCollection<Notification> notifications,
        CancellationToken cancellationToken = default);
}
