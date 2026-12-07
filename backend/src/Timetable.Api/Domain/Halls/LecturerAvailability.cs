using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Halls;

/// <summary>
/// A weekly window when a lecturer can teach (Available = true) or cannot, in Sri Lanka time.
/// </summary>
public class LecturerAvailability : BaseEntity
{
    public Guid LecturerId { get; set; }
    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public bool Available { get; set; }
    public string? Reason { get; set; }

    public Lecturer Lecturer { get; set; } = null!;
}
