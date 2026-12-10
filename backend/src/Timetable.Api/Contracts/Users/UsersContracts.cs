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
    string? LecturerName = null);

public sealed class UserQuery : PageQuery
{
    /// <summary>Only users with this role, e.g. "Student".</summary>
    public string? Role { get; set; }
}

/// <param name="BatchId">Required for students; ignored for other roles.</param>
/// <param name="LecturerId">
/// For lecturers: the lecturer record (from Academic Data) this account belongs to. Optional; it can
/// also be linked later with PUT /users/{id}/lecturer. Ignored for other roles.
/// </param>
public sealed record CreateUserRequest(
    string Email,
    string FullName,
    string Password,
    string Role,
    Guid? BatchId = null,
    Guid? LecturerId = null);

/// <summary>PUT /users/{id}/lecturer. Null unlinks the account from its lecturer record.</summary>
public sealed record LinkLecturerRequest(Guid? LecturerId);
