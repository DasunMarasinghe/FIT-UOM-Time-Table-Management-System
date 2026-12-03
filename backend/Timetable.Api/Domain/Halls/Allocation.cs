using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Halls;

/// <summary>A lecturer assigned to teach an offering, with the weekly hours they take.</summary>
public class Allocation : BaseEntity
{
    public Guid OfferingId { get; set; }
    public Guid LecturerId { get; set; }
    public int WeeklyHours { get; set; }
    public AllocationRole Role { get; set; } = AllocationRole.Main;

    public Offering Offering { get; set; } = null!;
    public Lecturer Lecturer { get; set; } = null!;
}
