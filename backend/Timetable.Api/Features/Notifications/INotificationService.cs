namespace Timetable.Api.Features.Notifications;

/// <summary>
/// The shared way for every module to notify users.
/// Call it after your own changes have been saved.
/// </summary>
public interface INotificationService
{
    Task NotifyAsync(
        NotificationEvent notificationEvent, CancellationToken cancellationToken = default);
}
