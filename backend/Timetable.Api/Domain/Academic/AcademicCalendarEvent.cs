using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Academic;

/// <summary>Dates with no regular classes: holidays, exam weeks, study weeks. Both dates inclusive.</summary>
public class AcademicCalendarEvent : BaseEntity
{
    public Guid SemesterId { get; set; }
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public CalendarEventType Type { get; set; }
    public string Name { get; set; } = string.Empty;

    public Semester Semester { get; set; } = null!;
}
