namespace Timetable.Api.Features.Notifications;

public interface IEmailQueue
{
    /// <summary>Queues the notice for sending in the background.</summary>
    ValueTask EnqueueAsync(
        Notification notification, CancellationToken cancellationToken = default);
}
