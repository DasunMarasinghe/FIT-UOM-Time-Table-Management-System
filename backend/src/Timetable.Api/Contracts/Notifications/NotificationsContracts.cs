using Timetable.Api.Common.Paging;
using Timetable.Api.Domain.Notifications;

namespace Timetable.Api.Contracts.Notifications;

public sealed record NotificationDto(
    Guid Id, NotificationType Type, string Title, string Body, string? Link,
    DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);

public sealed class NotificationQuery : PageQuery
{
    public bool UnreadOnly { get; set; }
}

public sealed record NotificationPreferencesDto(
    bool TimetableChanges, bool RequestDecisions, bool ClassReminders, bool EmailEnabled);

public sealed record UnreadCountDto(int Unread);

public sealed record MarkedReadDto(int Marked);
