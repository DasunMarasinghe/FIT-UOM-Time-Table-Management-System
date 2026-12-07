namespace Timetable.Api.Contracts.Auth;

public record AuthResponse(
    string Token,
    DateTime ExpiresAt,
    UserResponse User);
