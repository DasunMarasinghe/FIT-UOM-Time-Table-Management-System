using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Common;
using Timetable.Api.Domain.Halls;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Domain.Timetable;

/// <summary>
/// A weekly class pattern (Member 3), e.g. "IN2101, Monday 08:15–10:15, Hall 03".
/// Its dated classes are <see cref="Occurrence"/> rows.
/// </summary>
public class Session : BaseEntity
{
    public Guid OfferingId { get; set; }

    /// <summary>
    /// The lecturer who teaches this class. They must be allocated to the offering
    /// (<c>TimetableGuards.EnsureAllocatedAsync</c>), so the allocation is checked, not stored here.
    /// </summary>
    public Guid LecturerId { get; set; }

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
    public Hall Hall { get; set; } = null!;
    public ICollection<Occurrence> Occurrences { get; set; } = [];
}
