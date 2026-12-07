using Timetable.Api.Common.Paging;

namespace Timetable.Api.Contracts.Users;

public sealed record UserListItemDto(
    string Id,
    string Email,
    string FullName,
    IReadOnlyList<string> Roles,
    Guid? BatchId,
    string? BatchName);

public sealed class UserQuery : PageQuery
{
    /// <summary>Only users with this role, e.g. "Student".</summary>
    public string? Role { get; set; }
}

/// <param name="BatchId">Required for students; ignored for other roles.</param>
public sealed record CreateUserRequest(
    string Email,
    string FullName,
    string Password,
    string Role,
    Guid? BatchId = null);
