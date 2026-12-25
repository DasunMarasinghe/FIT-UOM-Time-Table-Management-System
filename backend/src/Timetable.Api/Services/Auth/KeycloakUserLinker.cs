using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Data;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Services.Auth;

/// <summary>
/// Turns a checked Keycloak token into the signed-in timetable user. Keycloak proves who the person
/// is; their roles, batch and lecturer record stay in this database. The first sign-in links the
/// Keycloak account to the timetable account with the same email; later sign-ins use that link,
/// so changing the email in Keycloak does not lose the account.
/// </summary>
public sealed class KeycloakUserLinker(ApplicationDbContext db, UserManager<ApplicationUser> userManager)
{
    /// <summary>The claims Keycloak puts in its access tokens.</summary>
    public const string SubjectClaim = "sub";
    public const string EmailClaim = "email";

    /// <summary>The signed-in user with their roles, or null when no timetable account matches.</summary>
    public async Task<ClaimsPrincipal?> ToTimetableUserAsync(ClaimsPrincipal keycloakUser, CancellationToken ct)
    {
        var subject = keycloakUser.FindFirstValue(SubjectClaim);
        if (string.IsNullOrEmpty(subject))
        {
            return null;
        }

        var user = await db.Users.SingleOrDefaultAsync(u => u.KeycloakId == subject, ct);

        if (user is null && keycloakUser.FindFirstValue(EmailClaim) is { Length: > 0 } email)
        {
            var normalized = userManager.NormalizeEmail(email);
            user = await db.Users.SingleOrDefaultAsync(u => u.NormalizedEmail == normalized && u.KeycloakId == null, ct);
            if (user is not null)
            {
                user.KeycloakId = subject;
                await db.SaveChangesAsync(ct);
            }
        }

        if (user is null)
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

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Keycloak", ClaimTypes.Name, ClaimTypes.Role));
    }
}
