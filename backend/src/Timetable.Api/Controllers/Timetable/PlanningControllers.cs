using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Timetable;
using Timetable.Api.Data;
using Timetable.Api.Services.Timetable;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Controllers.Timetable;

/// <summary>Who may change the timetable.</summary>
public static class TimetableRoles
{
    public const string Editors = Roles.Admin + "," + Roles.Coordinator;
}

/// <summary>Finds times when a batch and a lecturer are both free (Member 3).</summary>
[ApiController]
[Authorize(Roles = TimetableRoles.Editors)]
[Route("api/v1/free-slots")]
[Produces("application/json")]
public class FreeSlotsController(FreeSlotService service) : ControllerBase
{
    /// <summary>The best times for a class, highest score first.</summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public Task<IReadOnlyList<FreeSlotDto>> Find([FromQuery] FreeSlotQuery query, CancellationToken ct) =>
        service.FindAsync(query, ct);
}

/// <summary>Offerings that still need timetable slots (Member 3).</summary>
[ApiController]
[Authorize(Roles = TimetableRoles.Editors)]
[Route("api/v1/offerings/unallocated")]
[Produces("application/json")]
public class UnallocatedOfferingsController(UnallocatedService service) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<UnallocatedOfferingDto>> List(
        [FromQuery] UnallocatedQuery query, CancellationToken ct) =>
        service.ListAsync(query, ct);
}

/// <summary>
/// Problems in a semester's saved timetable, and ranked fixes for each (Member 3).
/// A fix with applyNow = true is applied by sending its sessionUpdate to PUT /sessions/{id}.
/// </summary>
[ApiController]
[Authorize(Roles = TimetableRoles.Editors)]
[Route("api/v1/clashes")]
[Produces("application/json")]
public class ClashesController(ProblemService service) : ControllerBase
{
    /// <summary>Every problem in the semester: blocking ones first, then by day and time.</summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public Task<IReadOnlyList<TimetableProblemDto>> List([FromQuery] ProblemQuery query, CancellationToken ct) =>
        service.ListAsync(query, ct);

    /// <summary>Ranked fixes for one problem, the smallest change first.</summary>
    [HttpGet("{problemId}/fixes")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ClashFixesDto> Fixes(string problemId, CancellationToken ct) =>
        service.GetFixesAsync(problemId, ct);
}

/// <summary>Summary numbers for the coordinator (Member 3).</summary>
[ApiController]
[Authorize(Roles = TimetableRoles.Editors)]
[Route("api/v1/dashboard/coordinator")]
[Produces("application/json")]
public class CoordinatorDashboardController(DashboardService service) : ControllerBase
{
    /// <summary>Numbers for the ACTIVE semester, or for the one given.</summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<CoordinatorDashboardDto> Get([FromQuery] Guid? semesterId, CancellationToken ct) =>
        service.GetCoordinatorAsync(semesterId, ct);
}
