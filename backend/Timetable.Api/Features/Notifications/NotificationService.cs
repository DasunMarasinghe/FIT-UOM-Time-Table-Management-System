namespace Timetable.Api.Features.Notifications;

public class NotificationService(
    IRecipientDirectory directory,
    INotificationStore store,
    IEmailQueue emailQueue,
    TimeProvider timeProvider) : INotificationService
{
    public async Task NotifyAsync(
        NotificationEvent notificationEvent, CancellationToken cancellationToken = default)
    {
        var recipients = await FindRecipientsAsync(notificationEvent, cancellationToken);

        if (notificationEvent.ActorId is not null)
        {
            recipients.Remove(notificationEvent.ActorId);
        }

        if (recipients.Count == 0)
        {
            return;
        }

        var preferences = await directory.GetPreferencesAsync(recipients, cancellationToken);
        var category = CategoryOf(notificationEvent.Kind);
        var createdAt = timeProvider.GetUtcNow();
        var defaults = new NotificationPreferences();

        var notices = new List<Notification>();
        var toEmail = new List<Notification>();

        foreach (var userId in recipients)
        {
            var preference = preferences.GetValueOrDefault(userId, defaults);

            if (!preference.Allows(category))
            {
                continue;
            }

            var notice = new Notification
            {
                UserId = userId,
                Title = notificationEvent.Title,
                Body = notificationEvent.Body,
                Link = notificationEvent.Link,
                CreatedAt = createdAt
            };

            notices.Add(notice);

            if (preference.EmailEnabled)
            {
                toEmail.Add(notice);
            }
        }

        if (notices.Count == 0)
        {
            return;
        }

        // Save first, so an email is never sent for a notice that was not stored.
        await store.AddRangeAsync(notices, cancellationToken);

        foreach (var notice in toEmail)
        {
            await emailQueue.EnqueueAsync(notice, cancellationToken);
        }
    }

    // A set, so a person who qualifies in two ways is notified once.
    private async Task<HashSet<string>> FindRecipientsAsync(
        NotificationEvent e, CancellationToken cancellationToken)
    {
        var recipients = new HashSet<string>();

        switch (e.Kind)
        {
            case NotificationKind.ClassChanged:
                Add(recipients, e.LecturerId);
                await AddBatchAsync(recipients, e.BatchId, cancellationToken);
                await AddHallManagerAsync(recipients, e.OldHallId, cancellationToken);
                await AddHallManagerAsync(recipients, e.NewHallId, cancellationToken);

                if (e.ActorId is not null && e.ActorId == e.LecturerId)
                {
                    recipients.UnionWith(
                        await directory.GetCoordinatorIdsAsync(cancellationToken));
                }

                break;

            case NotificationKind.RequestSubmitted:
                recipients.UnionWith(e.ApproverIds);
                break;

            case NotificationKind.RequestApproved:
                Add(recipients, e.RequesterId);
                Add(recipients, e.LecturerId);
                await AddBatchAsync(recipients, e.BatchId, cancellationToken);
                break;

            case NotificationKind.RequestRejected:
            case NotificationKind.RequestNeedsNewTime:
                Add(recipients, e.RequesterId);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(e), e.Kind, "Unknown event kind.");
        }

        return recipients;
    }

    private static NotificationCategory CategoryOf(NotificationKind kind) =>
        kind == NotificationKind.ClassChanged
            ? NotificationCategory.TimetableChanges
            : NotificationCategory.RequestDecisions;

    private static void Add(HashSet<string> recipients, string? userId)
    {
        if (userId is not null)
        {
            recipients.Add(userId);
        }
    }

    private async Task AddBatchAsync(
        HashSet<string> recipients, Guid? batchId, CancellationToken cancellationToken)
    {
        if (batchId is { } id)
        {
            recipients.UnionWith(
                await directory.GetBatchMemberIdsAsync(id, cancellationToken));
        }
    }

    private async Task AddHallManagerAsync(
        HashSet<string> recipients, Guid? hallId, CancellationToken cancellationToken)
    {
        if (hallId is { } id)
        {
            Add(recipients, await directory.GetHallManagerIdAsync(id, cancellationToken));
        }
    }
}
