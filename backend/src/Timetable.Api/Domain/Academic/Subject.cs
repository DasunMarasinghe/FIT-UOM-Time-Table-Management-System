using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Academic;

public class Subject : BaseEntity
{
    /// <summary>Two letters and four digits, e.g. IN2101.</summary>
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public Guid DepartmentId { get; set; }
    public decimal Credits { get; set; }
    public int WeeklyHours { get; set; }

    public Department Department { get; set; } = null!;
    public ICollection<Offering> Offerings { get; set; } = [];
}
