namespace Timetable.Api.Contracts.Auth;

/// <summary>POST /api/auth/change-password, for a signed-in user who knows their password.</summary>
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

/// <summary>POST /api/auth/forgot-password: emails a reset link if the account exists.</summary>
public sealed record ForgotPasswordRequest(string Email);

/// <summary>POST /api/auth/reset-password: the email and token come from the reset link.</summary>
public sealed record ResetPasswordRequest(string Email, string Token, string NewPassword);
