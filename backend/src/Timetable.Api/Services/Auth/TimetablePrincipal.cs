using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Services.Auth;

/// <summary>
/// The signed-in person as this database knows them now. Both ways of signing in use it on every
/// request, so a role change or a deactivated account takes effect at once instead of when the
/// token runs out.
/// </summary>
public sealed class TimetablePrincipal(UserManager<ApplicationUser> userManager)
{
    /// <summary>The person with their current roles, or null when the account is deactivated.</summary>
    public async Task<ClaimsPrincipal?> CreateAsync(ApplicationUser user, string authenticationType)
    {
        if (!user.IsActive)
        {
            return null;
        }

        var roles = await userManager.GetRolesAsync(user);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Email, user.Email ?? string.Empty),
        };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType, ClaimTypes.Name, ClaimTypes.Role));
    }

    /// <summary>For the API's own tokens: null when the account is gone or deactivated.</summary>
    public async Task<ClaimsPrincipal?> FromLocalTokenAsync(ClaimsPrincipal token) =>
        userManager.GetUserId(token) is { } id && await userManager.FindByIdAsync(id) is { } user
            ? await CreateAsync(user, "Local")
            : null;
}
