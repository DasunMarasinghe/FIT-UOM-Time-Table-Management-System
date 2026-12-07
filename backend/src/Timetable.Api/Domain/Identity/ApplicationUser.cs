using Microsoft.AspNetCore.Identity;

namespace Timetable.Api.Domain.Identity;

public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;

    /// <summary>
    /// The batch a student belongs to; it decides which timetable the student sees.
    /// Null for staff, and for students who have not been placed in a batch yet.
    /// </summary>
    public Guid? BatchId { get; set; }
}
