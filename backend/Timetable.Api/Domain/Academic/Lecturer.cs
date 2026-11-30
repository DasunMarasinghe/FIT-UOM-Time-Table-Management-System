using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Academic;

public class Lecturer : BaseEntity
{
    /// <summary>
    /// Link to the sign-in account (ASP.NET Identity user id, a string).
    /// Null until the lecturer has an account, e.g. after a CSV import.
    /// </summary>
    public string? UserId { get; set; }

    /// <summary>Kept here so lecturers can be listed, imported and allocated before they have an account.</summary>
    public string FullName { get; set; } = string.Empty;
    public string? Email { get; set; }

    public Guid DepartmentId { get; set; }
    /// <summary>e.g. "Dr.", "Prof.", "Mr.", "Ms."</summary>
    public string Title { get; set; } = string.Empty;
    public int MaxWeeklyHours { get; set; }

    public Department Department { get; set; } = null!;
}
