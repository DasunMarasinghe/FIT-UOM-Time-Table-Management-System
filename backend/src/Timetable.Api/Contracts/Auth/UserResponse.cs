namespace Timetable.Api.Contracts.Auth;

public record UserResponse(
    string Id,
    string Email,
    string FullName,
    IList<string> Roles);
