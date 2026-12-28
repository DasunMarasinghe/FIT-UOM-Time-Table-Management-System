using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Timetable.Api.Common.RateLimiting;
using Timetable.Api.Contracts.Auth;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Auth;

namespace Timetable.Api.Controllers.Auth;

[ApiController]
[Route("api/auth")]
public class AuthController(
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager,
    TokenService tokenService,
    PasswordResetService passwordReset,
    IOptions<KeycloakOptions> keycloakOptions) : ControllerBase
{
    private const string InvalidCredentialsMessage =
        "The email or password is incorrect.";

    /// <summary>Tells the website whether to show its own sign-in page or send people to Keycloak.</summary>
    [HttpGet("config")]
    [AllowAnonymous]
    public AuthConfigResponse Config()
    {
        var keycloak = keycloakOptions.Value;
        return keycloak.Enabled
            ? new AuthConfigResponse("keycloak", keycloak.Url.TrimEnd('/'), keycloak.Realm, keycloak.WebClientId,
                keycloak.DevTunnelOrigin)
            : new AuthConfigResponse("local", null, null, null);
    }

    [HttpPost("login")]
    [LocalSignInOnly]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request)
    {
        var user = await userManager.FindByEmailAsync(request.Email.Trim());

        if (user is null)
        {
            return Unauthorized(new { message = InvalidCredentialsMessage });
        }

        var result = await signInManager.CheckPasswordSignInAsync(
            user,
            request.Password,
            lockoutOnFailure: true);

        // Same response for every failure (wrong password, locked out, deactivated, ...)
        // so callers cannot discover which emails are registered.
        if (!result.Succeeded || !user.IsActive)
        {
            return Unauthorized(new { message = InvalidCredentialsMessage });
        }

        var roles = await userManager.GetRolesAsync(user);
        var (token, expiresAt) = tokenService.CreateToken(user, roles);

        return Ok(new AuthResponse(token, expiresAt, ToUserResponse(user, roles)));
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserResponse>> Me()
    {
        var user = await userManager.GetUserAsync(User);

        if (user is null)
        {
            return Unauthorized();
        }

        var roles = await userManager.GetRolesAsync(user);

        return Ok(ToUserResponse(user, roles));
    }

    /// <summary>A signed-in user changes their own password (My Profile, screen 29).</summary>
    [HttpPost("change-password")]
    [LocalSignInOnly]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request)
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (result.Succeeded)
        {
            return NoContent();
        }

        // Identity reports a wrong current password as "PasswordMismatch".
        return result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch))
            ? FieldProblem("currentPassword", ["The current password is incorrect."])
            : FieldProblem("newPassword", result.Errors.Select(e => e.Description).ToArray());
    }

    /// <summary>
    /// Emails a password reset link to the account's registered address. Always 202, whether or not
    /// the email is registered, so this cannot be used to find accounts. Rate-limited like sign-in.
    /// </summary>
    [HttpPost("forgot-password")]
    [LocalSignInOnly]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken ct)
    {
        await passwordReset.SendResetLinkAsync(request.Email, ct);
        return Accepted(new
        {
            message = "If an account uses that email, a link to reset the password has been sent to it.",
        });
    }

    /// <summary>Sets a new password with the token from the reset email.</summary>
    [HttpPost("reset-password")]
    [LocalSignInOnly]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request)
    {
        var result = await passwordReset.ResetAsync(request.Email, request.Token, request.NewPassword);
        if (result.Succeeded)
        {
            return NoContent();
        }

        return result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken))
            ? FieldProblem("token", ["This reset link is invalid or has expired. Ask for a new one."])
            : FieldProblem("newPassword", result.Errors.Select(e => e.Description).ToArray());
    }

    /// <summary>400 in the same shape as FluentValidationFilter: code VALIDATION, errors by field.</summary>
    private BadRequestObjectResult FieldProblem(string field, string[] messages)
    {
        var problem = new ValidationProblemDetails(new Dictionary<string, string[]> { [field] = messages })
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Validation failed",
            Instance = HttpContext.Request.Path,
        };
        problem.Extensions["code"] = "VALIDATION";
        return BadRequest(problem);
    }

    private static UserResponse ToUserResponse(
        ApplicationUser user,
        IList<string> roles) =>
        new(user.Id, user.Email ?? string.Empty, user.FullName, roles);
}
