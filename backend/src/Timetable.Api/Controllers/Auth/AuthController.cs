using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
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
    TokenService tokenService) : ControllerBase
{
    private const string InvalidCredentialsMessage =
        "The email or password is incorrect.";

    [HttpPost("login")]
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

        // Same response for every failure (wrong password, locked out, ...)
        // so callers cannot discover which emails are registered.
        if (!result.Succeeded)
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

    private static UserResponse ToUserResponse(
        ApplicationUser user,
        IList<string> roles) =>
        new(user.Id, user.Email ?? string.Empty, user.FullName, roles);
}
