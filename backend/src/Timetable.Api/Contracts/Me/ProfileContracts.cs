namespace Timetable.Api.Contracts.Me;

/// <summary>
/// GET /api/v1/me/profile (screen 29). Email and roles are managed by the administrator, so they
/// are shown but cannot be changed here.
/// </summary>
/// <param name="Department">The lecturer's department; null for other accounts.</param>
/// <param name="BatchName">The student's batch; null for other accounts.</param>
/// <param name="LecturerId">The linked lecturer record, e.g. for the free-slot search; null when not linked.</param>
/// <param name="LecturerTitle">e.g. "Dr."; null when the account is not linked to a lecturer record.</param>
public sealed record ProfileDto(
    string Id,
    string Email,
    string FullName,
    string? PhoneNumber,
    IReadOnlyList<string> Roles,
    string? Department,
    string? BatchName,
    Guid? LecturerId,
    string? LecturerTitle);

/// <summary>PUT /api/v1/me/profile: the details a person may change themselves.</summary>
public sealed record UpdateProfileRequest(string FullName, string? PhoneNumber);
