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

    /// <summary>
    /// A student's university index number, e.g. 244122X: two-digit intake year, four digits
    /// and a capital letter. Unique where set; null for staff. CA exams seat students by it.
    /// TEMPORARY (Member 2): the column only. Member 1 adds the format check, the users API
    /// and the Users &amp; Access page.
    /// </summary>
    public string? IndexNumber { get; set; }

    /// <summary>
    /// The Keycloak account ("sub") this user signs in with, when Keycloak is enabled. Set when the
    /// API creates the Keycloak account, or at the first Keycloak sign-in with this email. Null otherwise.
    /// </summary>
    public string? KeycloakId { get; set; }
}
