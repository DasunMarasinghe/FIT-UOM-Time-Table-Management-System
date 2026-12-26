using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Timetable.Api.Contracts.Me;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Me;
using Timetable.Api.Services.Requests;

namespace Timetable.Api.Controllers.Me;

/// <summary>The signed-in person's own timetable and home screen (Member 5).</summary>
[ApiController]
[Authorize]
[Route("api/v1")]
[Produces("application/json")]
public sealed class MyTimetableController(
    MyTimetableService service,
    UserManager<ApplicationUser> userManager) : ControllerBase
{
    private Caller Caller => new(
        userManager.GetUserId(User) ?? throw new UnauthorizedAccessException("The token has no user id."),
        User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToHashSet());

    /// <summary>One week. ?week=2027-01-12 may be any date in it; leave it out for this week.</summary>
    /// <param name="halls">For hall managers who also teach: their halls' classes instead of their own.</param>
    [HttpGet("me/timetable")]
    public async Task<MyTimetableDto> Week(
        [FromQuery] DateOnly? week, CancellationToken ct, [FromQuery] bool halls = false) =>
        await service.GetWeekAsync(await service.ResolveAsync(Caller, ct, halls), week, ct);

    [HttpGet("dashboard/lecturer")]
    [Authorize(Roles = Roles.Lecturer)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<PersonalDashboardDto> Lecturer(CancellationToken ct)
    {
        var audience = await service.LecturerAsync(Caller, ct)
            ?? throw new RequestException(StatusCodes.Status403Forbidden, "NOT_A_LECTURER", "No lecturer record",
                "Your account is not linked to a lecturer record. Ask an administrator.");
        return await service.GetDashboardAsync(Caller, audience, ct);
    }

    [HttpGet("dashboard/student")]
    [Authorize(Roles = Roles.Student + "," + Roles.StudentRep)]
    public async Task<PersonalDashboardDto> Student(CancellationToken ct) =>
        await service.GetDashboardAsync(Caller, await service.BatchAsync(Caller, ct), ct);
}
