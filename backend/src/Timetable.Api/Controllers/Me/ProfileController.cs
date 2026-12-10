using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Contracts.Me;
using Timetable.Api.Data;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Controllers.Me;

/// <summary>
/// My Profile (screen 29): every signed-in person reads and edits their own name and phone number.
/// Email and roles are managed by the administrator (Users &amp; Access). Notification preferences
/// are at /api/v1/me/notification-preferences and the calendar feed at /api/v1/me/calendar-feed.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/me/profile")]
[Produces("application/json")]
public sealed class ProfileController(
    ApplicationDbContext db,
    UserManager<ApplicationUser> userManager) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ProfileDto>> Get(CancellationToken ct)
    {
        var user = await userManager.GetUserAsync(User);
        return user is null ? Unauthorized() : await ToDtoAsync(user, ct);
    }

    [HttpPut]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ProfileDto>> Update(UpdateProfileRequest request, CancellationToken ct)
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        user.FullName = request.FullName.Trim();
        user.PhoneNumber = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();

        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "Could not save the profile: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        }

        return await ToDtoAsync(user, ct);
    }

    private async Task<ProfileDto> ToDtoAsync(ApplicationUser user, CancellationToken ct)
    {
        var roles = await userManager.GetRolesAsync(user);

        var lecturer = await db.Lecturers.AsNoTracking()
            .Where(l => l.UserId == user.Id)
            .Select(l => new { l.Id, l.Title, Department = l.Department.Name })
            .FirstOrDefaultAsync(ct);

        var batchName = user.BatchId is null
            ? null
            : await db.Batches.Where(b => b.Id == user.BatchId).Select(b => b.Name).FirstOrDefaultAsync(ct);

        return new ProfileDto(
            user.Id, user.Email ?? string.Empty, user.FullName, user.PhoneNumber, roles.Order().ToList(),
            lecturer?.Department, batchName, lecturer?.Id, lecturer?.Title);
    }
}
