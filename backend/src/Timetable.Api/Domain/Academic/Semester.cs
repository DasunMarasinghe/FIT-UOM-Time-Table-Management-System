using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Academic;

public class Semester : BaseEntity
{
    /// <summary>e.g. "2026/2027".</summary>
    public string AcademicYear { get; set; } = string.Empty;
    public int Number { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public WeekPattern WeekPattern { get; set; } = WeekPattern.Weekly;
    public SemesterStatus Status { get; set; } = SemesterStatus.Draft;

    public ICollection<AcademicCalendarEvent> CalendarEvents { get; set; } = [];
    public ICollection<Offering> Offerings { get; set; } = [];
}
