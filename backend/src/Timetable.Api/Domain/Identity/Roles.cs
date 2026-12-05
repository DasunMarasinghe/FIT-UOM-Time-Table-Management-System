namespace Timetable.Api.Domain.Identity;

/// <summary>The six system roles. Use these constants in [Authorize(Roles = ...)].</summary>
public static class Roles
{
    public const string Admin = "Admin";
    public const string Lecturer = "Lecturer";
    public const string Student = "Student";
    public const string Coordinator = "Coordinator";
    public const string HallManager = "HallManager";
    public const string StudentRep = "StudentRep";

    public static readonly string[] All = [Admin, Coordinator, Lecturer, HallManager, StudentRep, Student];
}
