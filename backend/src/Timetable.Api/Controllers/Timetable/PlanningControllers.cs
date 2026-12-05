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
