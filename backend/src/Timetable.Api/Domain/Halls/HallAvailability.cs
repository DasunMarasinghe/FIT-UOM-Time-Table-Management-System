using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Halls;

/// <summary>
/// A weekly window when a hall is open (Available = true) or closed, in Sri Lanka time.
/// Null effective dates mean no limit.
/// </summary>
public class HallAvailability : BaseEntity
{
    public Guid HallId { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public bool Available { get; set; } = true;
    public DateOnly? EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }

    public Hall Hall { get; set; } = null!;
}
