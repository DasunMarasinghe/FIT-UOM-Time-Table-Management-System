using Timetable.Api.Domain.Common;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Domain.Timetable;

namespace Timetable.Api.Domain.Changes;

public enum SessionChangeType
{
    Cancel,

    /// <summary>A new date or time (and possibly a new hall).</summary>
    Reschedule,

    /// <summary>Same date and time, another hall.</summary>
    Relocate,
}

/// <summary>
/// One change made to one dated class (Member 5; AD-03, SD-03). Rows are history and are never
/// edited. Dates and times are Sri Lanka wall-clock values.
/// </summary>
public class SessionChange : BaseEntity
{
    public Guid OccurrenceId { get; set; }

    public SessionChangeType Type { get; set; }

    public string Reason { get; set; } = string.Empty;

    public string ChangedByUserId { get; set; } = string.Empty;

    public DateOnly PreviousDate { get; set; }
    public TimeOnly PreviousStartTime { get; set; }
    public TimeOnly PreviousEndTime { get; set; }
    public Guid PreviousHallId { get; set; }

    // Null for a cancellation.
    public DateOnly? NewDate { get; set; }
    public TimeOnly? NewStartTime { get; set; }
    public TimeOnly? NewEndTime { get; set; }
    public Guid? NewHallId { get; set; }

    public Occurrence Occurrence { get; set; } = null!;
    public Hall PreviousHall { get; set; } = null!;
    public Hall? NewHall { get; set; }
}
