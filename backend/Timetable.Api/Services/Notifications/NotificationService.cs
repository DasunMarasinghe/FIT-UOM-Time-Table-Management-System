using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Data;
using Timetable.Api.Domain.Notifications;

namespace Timetable.Api.Services.Notifications;

public sealed record NotificationDto(
    Guid Id, NotificationType Type, string Title, string Body, string? Link,
    DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);

public sealed class NotificationQuery : PageQuery
{
    public bool UnreadOnly { get; set; }
}

public sealed record NotificationPreferencesDto(
    bool TimetableChanges, bool RequestDecisions, bool ClassReminders, bool EmailEnabled);

/// <summary>
/// Shared by every module (Member 5): call NotifyAsync after a change that people must know about.
/// Never write Notification rows directly.
/// </summary>
public interface INotificationService
{
    /// <summary>
    /// Sends one notice to each user: duplicates are merged, <paramref name="actorUserId"/>
    /// (the person who made the change) is skipped, and users who switched this type off are skipped.
    /// Saves immediately. Returns how many notices were created.
    /// </summary>
    Task<int> NotifyAsync(
        IEnumerable<string> userIds,
        NotificationType type,
        string title,
        string body,
        string? link = null,
        string? actorUserId = null,
        CancellationToken ct = default);
}

public sealed class NotificationService(ApplicationDbContext db) : INotificationService
{
    public async Task<int> NotifyAsync(
        IEnumerable<string> userIds,
        NotificationType type,
        string title,
        string body,
        string? link = null,
        string? actorUserId = null,
        CancellationToken ct = default)
    {
        var recipients = userIds
            .Where(id => !string.IsNullOrWhiteSpace(id) && id != actorUserId)
            .Distinct()
            .ToList();

        if (recipients.Count == 0)
        {
            return 0;
        }

        // Users without a preferences row get everything.
        var preferences = await db.NotificationPreferences
            .Where(p => recipients.Contains(p.UserId))
            .ToListAsync(ct);
        var optedOut = preferences.Where(p => !p.Allows(type)).Select(p => p.UserId).ToHashSet();

        var notices = recipients
            .Where(id => !optedOut.Contains(id))
            .Select(id => new Notification { UserId = id, Type = type, Title = title, Body = body, Link = link })
            .ToList();

        db.Notifications.AddRange(notices);
        await db.SaveChangesAsync(ct);
        return notices.Count;
    }

    public Task<PagedResult<NotificationDto>> ListAsync(string userId, NotificationQuery query, CancellationToken ct)
    {
        var notices = db.Notifications.AsNoTracking().Where(n => n.UserId == userId);
        if (query.UnreadOnly)
        {
            notices = notices.Where(n => n.ReadAt == null);
        }

        // Ids are UUID v7, so they sort by creation time (newest first).
        return notices
            .OrderByDescending(n => n.Id)
            .Select(n => new NotificationDto(n.Id, n.Type, n.Title, n.Body, n.Link, n.CreatedAt, n.ReadAt))
            .ToPagedAsync(query, ct);
    }

    public Task<int> CountUnreadAsync(string userId, CancellationToken ct) =>
        db.Notifications.CountAsync(n => n.UserId == userId && n.ReadAt == null, ct);

    public async Task MarkReadAsync(string userId, Guid id, CancellationToken ct)
    {
        // Someone else's notice is reported as "not found", so ids cannot be probed.
        var notice = await db.Notifications.SingleOrDefaultAsync(n => n.Id == id && n.UserId == userId, ct)
            ?? throw new NotFoundException("Notification", id);

        if (notice.ReadAt is null)
        {
            notice.ReadAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<int> MarkAllReadAsync(string userId, CancellationToken ct)
    {
        var unread = await db.Notifications.Where(n => n.UserId == userId && n.ReadAt == null).ToListAsync(ct);
        var now = DateTimeOffset.UtcNow;
        foreach (var notice in unread)
        {
            notice.ReadAt = now;
        }

        await db.SaveChangesAsync(ct);
        return unread.Count;
    }

    public async Task<NotificationPreferencesDto> GetPreferencesAsync(string userId, CancellationToken ct)
    {
        var p = await db.NotificationPreferences.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == userId, ct)
            ?? new NotificationPreference();
        return ToDto(p);
    }

    public async Task<NotificationPreferencesDto> SavePreferencesAsync(
        string userId, NotificationPreferencesDto request, CancellationToken ct)
    {
        var p = await db.NotificationPreferences.SingleOrDefaultAsync(x => x.UserId == userId, ct);
        if (p is null)
        {
            p = new NotificationPreference { UserId = userId };
            db.NotificationPreferences.Add(p);
        }

        p.TimetableChanges = request.TimetableChanges;
        p.RequestDecisions = request.RequestDecisions;
        p.ClassReminders = request.ClassReminders;
        p.EmailEnabled = request.EmailEnabled;
        await db.SaveChangesAsync(ct);
        return ToDto(p);
    }

    private static NotificationPreferencesDto ToDto(NotificationPreference p) =>
        new(p.TimetableChanges, p.RequestDecisions, p.ClassReminders, p.EmailEnabled);
}
