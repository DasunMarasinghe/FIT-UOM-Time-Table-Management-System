namespace Timetable.Api.Auth;

/// <summary>
/// The six roles from the backend plan. Use these constants in [Authorize(Roles = ...)].
/// Role names must match the roles Member 1 seeds into ASP.NET Identity.
/// </summary>
public static class Roles
{
    public const string Admin = "ADMIN";
    public const string Coordinator = "COORDINATOR";
    public const string Lecturer = "LECTURER";
    public const string HallManager = "HALL_MANAGER";
    public const string StudentRep = "STUDENT_REP";
    public const string Student = "STUDENT";
}
