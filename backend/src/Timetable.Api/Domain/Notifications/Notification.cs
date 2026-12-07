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

    /// <summary>When the email copy was sent. Null means not (yet) emailed.</summary>
    public DateTimeOffset? EmailedAt { get; set; }

    /// <summary>Where the email copy stands; the background sender picks up PENDING rows.</summary>
    public EmailStatus EmailStatus { get; set; } = EmailStatus.Pending;

    /// <summary>How many times sending the email failed. Gives up after 3.</summary>
    public int EmailAttempts { get; set; }

    /// <summary>The last sending error, for troubleshooting.</summary>
    public string? EmailError { get; set; }
}

public enum EmailStatus
{
    /// <summary>Waiting for the background sender.</summary>
    Pending,

    Sent,

    /// <summary>Not sent on purpose: email turned off, no address, or too old.</summary>
    Skipped,

    /// <summary>Gave up after 3 failed attempts.</summary>
    Failed,
}
