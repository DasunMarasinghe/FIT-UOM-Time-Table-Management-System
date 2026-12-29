using Timetable.Api.Common.Paging;

namespace Timetable.Api.Contracts.Users;

/// <param name="LecturerId">The lecturer record this account signs in as; null when not linked.</param>
public sealed record UserListItemDto(
    string Id,
    string Email,
    string FullName,
    IReadOnlyList<string> Roles,
    Guid? BatchId,
    string? BatchName,
    Guid? LecturerId = null,
    string? LecturerName = null,
    string? IndexNumber = null,
    bool IsActive = true);

public sealed class UserQuery : PageQuery
{
    public string? Sort { get; set; }
    /// <summary>Only users with this role, e.g. "Student".</summary>
    public string? Role { get; set; }
}

/// <param name="Email">Must end with "Accounts:EmailDomain" (uom.lk) when that is set.</param>
/// <param name="Roles">
/// One or more. Staff roles can be combined; a student can also be a student representative.
/// Student and staff roles cannot be mixed.
/// </param>
/// <param name="BatchId">Required for students and student representatives; ignored for other roles.</param>
/// <param name="LecturerId">
/// For lecturers: the lecturer record (from Academic Data) this account belongs to. Optional; it can
/// also be linked later with PUT /users/{id}/lecturer. Ignored for other roles.
/// </param>
/// <param name="IndexNumber">For students. Optional; ignored for other roles.</param>
public sealed record CreateUserRequest(
    string Email,
    string FullName,
    string Password,
    IReadOnlyList<string> Roles,
    Guid? BatchId = null,
    Guid? LecturerId = null,
    string? IndexNumber = null);

/// <summary>
/// PUT /users/{id}. The email cannot change: it is how the person signs in. The given roles
/// replace the old ones, and losing the Lecturer or HallManager role unlinks the lecturer record or buildings.
/// </summary>
/// <param name="BatchId">Required for students and student representatives; cleared for other roles.</param>
/// <param name="IndexNumber">For students; optional, but a CA exam cannot seat them without it.</param>
public sealed record UpdateUserRequest(
    string FullName,
    IReadOnlyList<string> Roles,
    Guid? BatchId = null,
    string? IndexNumber = null);

/// <summary>PUT /users/{id}/active. False stops the person signing in; true lets them in again.</summary>
public sealed record SetUserActiveRequest(bool Active);

/// <summary>PUT /users/{id}/lecturer. Null unlinks the account from its lecturer record.</summary>
public sealed record LinkLecturerRequest(Guid? LecturerId);
