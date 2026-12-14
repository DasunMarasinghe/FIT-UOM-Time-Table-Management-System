using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Timetable.Api.Contracts.Me;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Me;

namespace Timetable.Api.Controllers.Me;

/// <summary>The administrator and hall manager dashboards (Member 5).</summary>
[ApiController]
[Route("api/v1/dashboard")]
[Produces("application/json")]
public class RoleDashboardsController(RoleDashboardService service, UserManager<ApplicationUser> users) : ControllerBase
{
    /// <summary>Totals and the state of the setup (screen 11).</summary>
    [HttpGet("admin")]
    [Authorize(Roles = Roles.Admin)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<AdminDashboardDto> Admin(CancellationToken ct) => service.AdminAsync(ct);

    /// <summary>The halls of the buildings you manage, today's bookings and closures (screen 22). Admins see every hall.</summary>
    [HttpGet("hall")]
    [Authorize(Roles = Roles.HallManager + "," + Roles.Admin)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<HallDashboardDto> Hall(CancellationToken ct) =>
        service.HallAsync(User.IsInRole(Roles.Admin) ? null : users.GetUserId(User), ct);
}
