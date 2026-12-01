using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Notifications;

/// <summary>
/// Which notices a user wants. A user with no row gets everything (all defaults are true),
/// so the row is only created the first time they change a setting.
/// </summary>
public class NotificationPreference : BaseEntity
{
    /// <summary>The ASP.NET Identity user id (AspNetUsers.Id). One row per user.</summary>
    public string UserId { get; set; } = string.Empty;

    public bool TimetableChanges { get; set; } = true;

    public bool RequestDecisions { get; set; } = true;

    public bool ClassReminders { get; set; } = true;

    /// <summary>Also send notices by email (in-app notices are always kept).</summary>
    public bool EmailEnabled { get; set; } = true;

    public bool Allows(NotificationType type) => type switch
    {
        NotificationType.TimetableChange => TimetableChanges,
        NotificationType.RequestDecision => RequestDecisions,
        NotificationType.ClassReminder => ClassReminders,
        _ => true,
    };
}
