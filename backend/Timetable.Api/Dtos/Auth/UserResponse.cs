namespace Timetable.Api.Dtos.Auth;

public record UserResponse(
    string Id,
    string Email,
    string FullName,
    IList<string> Roles);
