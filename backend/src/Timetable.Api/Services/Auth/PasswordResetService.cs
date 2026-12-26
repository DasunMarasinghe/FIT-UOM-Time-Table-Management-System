using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Notifications.Email;

namespace Timetable.Api.Services.Auth;

/// <summary>
/// "Forgot password": emails a one-time reset link to the account's registered address.
/// The link opens the website's /reset-password page, which posts the token back to
/// /api/auth/reset-password. Tokens come from ASP.NET Identity: they expire (1 day by default)
/// and stop working once the password changes.
/// </summary>
public sealed class PasswordResetService(
    UserManager<ApplicationUser> userManager,
    IEmailSender emailSender,
    IOptions<EmailOptions> emailOptions,
    ILogger<PasswordResetService> logger)
{
    /// <summary>
    /// Sends the link if the email belongs to an account. Says nothing either way, so callers
    /// cannot find out which emails are registered; send failures are logged, not returned.
    /// </summary>
    public async Task SendResetLinkAsync(string email, CancellationToken ct)
    {
        var user = await userManager.FindByEmailAsync(email.Trim());
        if (user?.Email is null || !user.IsActive)
        {
            return;
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var link = $"{emailOptions.Value.AppBaseUrl.TrimEnd('/')}/reset-password" +
                   $"?email={Uri.EscapeDataString(user.Email)}&token={Uri.EscapeDataString(token)}";

        var body =
            $"Hello {user.FullName},\n\n" +
            "Someone asked to reset the password of your UOM FIT Timetable account.\n" +
            $"To choose a new password, open this link:\n\n{link}\n\n" +
            "The link works once and expires after a day. If you did not ask for this, " +
            "you can ignore this email; your password has not changed.\n";

        try
        {
            await emailSender.SendAsync(
                new EmailMessage(user.Email, user.FullName, "Reset your timetable password", body), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not send the password reset email to user {UserId}.", user.Id);
        }
    }

    /// <summary>Sets the new password; a failed result holds Identity's reasons (bad token, weak password).</summary>
    public async Task<IdentityResult> ResetAsync(string email, string token, string newPassword)
    {
        var user = await userManager.FindByEmailAsync(email.Trim());
        if (user is null)
        {
            // Same answer as a wrong token, so the endpoint does not reveal registered emails.
            return IdentityResult.Failed(new IdentityErrorDescriber().InvalidToken());
        }

        var result = await userManager.ResetPasswordAsync(user, token, newPassword);
        if (result.Succeeded)
        {
            // Proving access to the mailbox also clears a lockout from earlier wrong passwords.
            await userManager.ResetAccessFailedCountAsync(user);
            await userManager.SetLockoutEndDateAsync(user, null);
        }

        return result;
    }
}
