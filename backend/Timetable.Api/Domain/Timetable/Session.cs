using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Common;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Domain.Timetable;

/// <summary>
/// A weekly class pattern (Member 3), e.g. "IN2101, Monday 08:15–10:15, Hall 03".
/// Its dated classes are <see cref="Occurrence"/> rows.
/// </summary>
public class Session : BaseEntity
{
    public Guid OfferingId { get; set; }

    /// <summary>TEMPORARY: replaced by allocation_id when Member 4's allocations exist.</summary>
    public Guid LecturerId { get; set; }

    /// <summary>TEMPORARY: no foreign key until Member 4's halls table exists.</summary>
    public Guid HallId { get; set; }

    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public SessionType SessionType { get; set; }
    public Recurrence Recurrence { get; set; }

    /// <summary>The single class date when <see cref="Recurrence"/> is ONCE.</summary>
    public DateOnly? OnceDate { get; set; }

    public SessionSource Source { get; set; } = SessionSource.Timetable;
    public bool IsOnline { get; set; }

    /// <summary>The lab or tutorial group (1 = G1). Null means the whole batch.</summary>
    public int? GroupNumber { get; set; }

    public Offering Offering { get; set; } = null!;
    public Lecturer Lecturer { get; set; } = null!;
    public ICollection<Occurrence> Occurrences { get; set; } = [];
}
