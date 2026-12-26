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

    /// <summary>Students and student representatives: they belong to a batch and have an index number.</summary>
    public static bool IsStudent(string role) => role is Student or StudentRep;

    /// <summary>
    /// The roles as they are stored: each once, and a student representative is also a student.
    /// </summary>
    public static IReadOnlyList<string> Complete(IEnumerable<string> roles)
    {
        var set = roles.ToHashSet();
        if (set.Contains(StudentRep)) set.Add(Student);
        return All.Where(set.Contains).ToList();
    }
}
