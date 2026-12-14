using Timetable.Api.Domain.Common;
using Timetable.Api.Domain.Timetable;

namespace Timetable.Api.Domain.Notifications;

/// <summary>
/// Records that the "class starts soon" notices for one dated class were sent (Member 5), so a
/// class is never reminded twice. It is kept per start time: a class moved to a new time is
/// reminded again for the new time.
/// </summary>
public class ClassReminder : BaseEntity
{
    public Guid OccurrenceId { get; set; }

    /// <summary>The start time (UTC) the reminder was for.</summary>
    public DateTimeOffset StartsAt { get; set; }

    public int NoticesSent { get; set; }

    public Occurrence Occurrence { get; set; } = null!;
}
