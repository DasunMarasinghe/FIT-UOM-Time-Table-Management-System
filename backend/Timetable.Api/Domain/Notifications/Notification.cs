using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Notifications;

/// <summary>What a notice is about; each kind can be switched off in the user's preferences.</summary>
public enum NotificationType
{
    /// <summary>A class was cancelled, rescheduled or moved.</summary>
    TimetableChange,

    /// <summary>A class request was approved, rejected or needs a new time.</summary>
    RequestDecision,

    /// <summary>A reminder before a class.</summary>
    ClassReminder,
}

/// <summary>One in-app notice for one user (Member 5).</summary>
public class Notification : BaseEntity
{
    /// <summary>The ASP.NET Identity user id (AspNetUsers.Id).</summary>
    public string UserId { get; set; } = string.Empty;

    public NotificationType Type { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    /// <summary>A path in the frontend to open, e.g. "/requests/0193...". Optional.</summary>
    public string? Link { get; set; }

    /// <summary>Null until the user opens or marks it read.</summary>
    public DateTimeOffset? ReadAt { get; set; }

    /// <summary>Set by the email sender (a later step). Null means not emailed.</summary>
    public DateTimeOffset? EmailedAt { get; set; }
}
