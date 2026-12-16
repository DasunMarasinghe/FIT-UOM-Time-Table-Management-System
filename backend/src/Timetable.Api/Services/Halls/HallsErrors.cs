using Timetable.Api.Common.Errors;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Services.Halls;

/// <summary>409 OVERLAP: a time window or maintenance period overlaps one already saved.</summary>
public sealed class OverlapException(string detail)
    : ApiException(StatusCodes.Status409Conflict, "OVERLAP", "Overlapping time", detail);

/// <summary>403 NO_LECTURER_PROFILE: the signed-in user is not linked to a lecturer record.</summary>
public sealed class NoLecturerProfileException()
    : ApiException(StatusCodes.Status403Forbidden, "NO_LECTURER_PROFILE", "No lecturer profile",
        "Your account is not linked to a lecturer record. Ask an administrator to link it.");

/// <summary>403 NOT_YOUR_HALL: a hall manager tried to change a hall or building they do not manage.</summary>
public sealed class NotYourHallException(string detail = "You can only change halls in buildings you manage.")
    : ApiException(StatusCodes.Status403Forbidden, "NOT_YOUR_HALL", "Not your hall", detail);

/// <summary>Roles allowed to change each part of the halls module, for [Authorize(Roles = ...)].</summary>
public static class HallsRoles
{
    /// <summary>Buildings, halls, equipment and opening hours.</summary>
    public const string HallWriters = Roles.Admin + "," + Roles.HallManager;

    /// <summary>Recording maintenance.</summary>
    public const string MaintenanceWriters =
        Roles.Admin + "," + Roles.HallManager + "," + Roles.Coordinator;

    /// <summary>Looking for a free hall.</summary>
    public const string SuggestionReaders = MaintenanceWriters;

    /// <summary>Allocating lecturers to offerings, and viewing or editing any lecturer's availability.</summary>
    public const string AllocationWriters = Roles.Admin + "," + Roles.Coordinator;
}

/// <summary>400 SEMESTER_REQUIRED: no semester was given and none is ACTIVE.</summary>
public sealed class SemesterRequiredException()
    : ApiException(StatusCodes.Status400BadRequest, "SEMESTER_REQUIRED", "Semester required",
        "No semester is ACTIVE. Say which one with ?semesterId=.");
