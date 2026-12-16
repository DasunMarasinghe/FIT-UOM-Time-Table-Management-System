using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Contracts.Halls;
using Timetable.Api.Data;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Academic;
using Timetable.Api.Services.Halls;

namespace Timetable.Api.Controllers.Halls;

// Halls and lecturer allocation endpoints (Member 4), all under /api/v1.
// Anyone signed in can read. Writes: see HallsRoles.

/// <summary>
/// Shared CRUD for buildings, halls and equipment types: Admin and HallManager can write, and
/// a hall manager only what they manage (each controller says what that means in its
/// <c>Check…</c> methods). Request bodies are validated by FluentValidationFilter before the
/// action runs.
/// </summary>
[ApiController]
[Authorize]
[Produces("application/json")]
public abstract class HallsCrudController<TDto, TRequest, TQuery>(ICrudService<TDto, TRequest, TQuery> service)
    : ControllerBase
    where TDto : IHasId
    where TQuery : PageQuery
{
    /// <summary>Throws 403 when the caller may not add this record. Nothing is checked by default.</summary>
    protected virtual Task CheckCreateAsync(TRequest request, CancellationToken ct) => Task.CompletedTask;

    /// <summary>
    /// Throws 403 when the caller may not change or delete this record. The request is null
    /// for a delete. Nothing is checked by default.
    /// </summary>
    protected virtual Task CheckChangeAsync(Guid id, TRequest? request, CancellationToken ct) => Task.CompletedTask;

    [HttpGet]
    public Task<PagedResult<TDto>> List([FromQuery] TQuery query, CancellationToken ct) => service.ListAsync(query, ct);

    [HttpGet("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<TDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost]
    [Authorize(Roles = HallsRoles.HallWriters)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TDto>> Create(TRequest request, CancellationToken ct)
    {
        await CheckCreateAsync(request, ct);
        var created = await service.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = HallsRoles.HallWriters)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<TDto> Update(Guid id, TRequest request, CancellationToken ct)
    {
        await CheckChangeAsync(id, request, ct);
        return await service.UpdateAsync(id, request, ct);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = HallsRoles.HallWriters)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await CheckChangeAsync(id, default, ct);
        await service.DeleteAsync(id, ct);
        return NoContent();
    }
}

/// <summary>A hall manager may add a building only as its manager, and change only their own.</summary>
[Route("api/v1/buildings")]
public class BuildingsController(BuildingService service, HallAccess access)
    : HallsCrudController<BuildingDto, BuildingRequest, PageQuery>(service)
{
    protected override Task CheckCreateAsync(BuildingRequest request, CancellationToken ct) =>
        access.EnsureCanCreateBuildingAsync(User, request.ManagerId, ct);

    protected override Task CheckChangeAsync(Guid id, BuildingRequest? request, CancellationToken ct) =>
        access.EnsureCanChangeBuildingAsync(User, id, ct);
}

[Route("api/v1/equipment")]
public class EquipmentController(EquipmentService service)
    : HallsCrudController<EquipmentDto, EquipmentRequest, PageQuery>(service);

/// <summary>
/// Halls, plus each hall's equipment and opening hours. A hall manager may add a hall to a
/// building they manage, and change only halls of such buildings.
/// </summary>
[Route("api/v1/halls")]
public class HallsController(
    HallService service,
    HallDetailsService details,
    HallSuggestionService suggestions,
    HallAccess access)
    : HallsCrudController<HallDto, HallRequest, HallQuery>(service)
{
    protected override Task CheckCreateAsync(HallRequest request, CancellationToken ct) =>
        access.EnsureCanChangeBuildingAsync(User, request.BuildingId, ct);

    protected override async Task CheckChangeAsync(Guid id, HallRequest? request, CancellationToken ct)
    {
        await access.EnsureCanChangeHallAsync(User, id, coordinatorsToo: false, ct);

        // Moving a hall into another building needs that building too.
        if (request is not null)
        {
            await access.EnsureCanChangeBuildingAsync(User, request.BuildingId, ct);
        }
    }

    /// <summary>Free halls that fit a class, the best first.</summary>
    [HttpGet("suggestions")]
    [Authorize(Roles = HallsRoles.SuggestionReaders)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<IReadOnlyList<HallSuggestionDto>> Suggest([FromQuery] HallSuggestionQuery query, CancellationToken ct) =>
        suggestions.FindAsync(query, ct);

    // ----- /halls/{hallId}/equipment -----

    [HttpGet("{hallId:guid}/equipment")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IReadOnlyList<HallEquipmentDto>> ListEquipment(Guid hallId, CancellationToken ct) =>
        details.ListEquipmentAsync(hallId, ct);

    [HttpGet("{hallId:guid}/equipment/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<HallEquipmentDto> GetEquipment(Guid hallId, Guid id, CancellationToken ct) =>
        details.GetEquipmentAsync(hallId, id, ct);

    [HttpPost("{hallId:guid}/equipment")]
    [Authorize(Roles = HallsRoles.HallWriters)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<HallEquipmentDto>> AddEquipment(
        Guid hallId, HallEquipmentRequest request, CancellationToken ct)
    {
        await CheckChangeAsync(hallId, default, ct);
        var created = await details.AddEquipmentAsync(hallId, request, ct);
        return CreatedAtAction(nameof(GetEquipment), new { hallId, id = created.Id }, created);
    }

    [HttpPut("{hallId:guid}/equipment/{id:guid}")]
    [Authorize(Roles = HallsRoles.HallWriters)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<HallEquipmentDto> UpdateEquipment(
        Guid hallId, Guid id, HallEquipmentRequest request, CancellationToken ct)
    {
        await CheckChangeAsync(hallId, default, ct);
        return await details.UpdateEquipmentAsync(hallId, id, request, ct);
    }

    [HttpDelete("{hallId:guid}/equipment/{id:guid}")]
    [Authorize(Roles = HallsRoles.HallWriters)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveEquipment(Guid hallId, Guid id, CancellationToken ct)
    {
        await CheckChangeAsync(hallId, default, ct);
        await details.RemoveEquipmentAsync(hallId, id, ct);
        return NoContent();
    }

    // ----- /halls/{hallId}/availability -----

    [HttpGet("{hallId:guid}/availability")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IReadOnlyList<HallAvailabilityDto>> ListAvailability(Guid hallId, CancellationToken ct) =>
        details.ListAvailabilityAsync(hallId, ct);

    [HttpGet("{hallId:guid}/availability/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<HallAvailabilityDto> GetAvailability(Guid hallId, Guid id, CancellationToken ct) =>
        details.GetAvailabilityAsync(hallId, id, ct);

    [HttpPost("{hallId:guid}/availability")]
    [Authorize(Roles = HallsRoles.HallWriters)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<HallAvailabilityDto>> AddAvailability(
        Guid hallId, HallAvailabilityRequest request, CancellationToken ct)
    {
        await CheckChangeAsync(hallId, default, ct);
        var created = await details.AddAvailabilityAsync(hallId, request, ct);
        return CreatedAtAction(nameof(GetAvailability), new { hallId, id = created.Id }, created);
    }

    [HttpPut("{hallId:guid}/availability/{id:guid}")]
    [Authorize(Roles = HallsRoles.HallWriters)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<HallAvailabilityDto> UpdateAvailability(
        Guid hallId, Guid id, HallAvailabilityRequest request, CancellationToken ct)
    {
        await CheckChangeAsync(hallId, default, ct);
        return await details.UpdateAvailabilityAsync(hallId, id, request, ct);
    }

    [HttpDelete("{hallId:guid}/availability/{id:guid}")]
    [Authorize(Roles = HallsRoles.HallWriters)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveAvailability(Guid hallId, Guid id, CancellationToken ct)
    {
        await CheckChangeAsync(hallId, default, ct);
        await details.RemoveAvailabilityAsync(hallId, id, ct);
        return NoContent();
    }
}

/// <summary>
/// Periods when a hall is closed: Admin and Coordinator record them for any hall, a hall
/// manager only for halls of buildings they manage.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/maintenance")]
[Produces("application/json")]
public class MaintenanceController(
    MaintenanceService service,
    MaintenanceImpactService impact,
    HallAccess access,
    UserManager<ApplicationUser> users) : ControllerBase
{
    /// <summary>Proposes a new hall for every class the closure affects. Changes nothing.</summary>
    [HttpGet("{id:guid}/relocation-plan")]
    [Authorize(Roles = HallsRoles.MaintenanceWriters)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<RelocationPlanDto> RelocationPlan(Guid id, CancellationToken ct) => impact.PlanAsync(id, ct);

    [HttpGet]
    public Task<PagedResult<MaintenanceDto>> List([FromQuery] MaintenanceQuery query, CancellationToken ct) =>
        service.ListAsync(query, ct);

    [HttpGet("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<MaintenanceDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost]
    [Authorize(Roles = HallsRoles.MaintenanceWriters)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MaintenanceDto>> Create(MaintenanceRequest request, CancellationToken ct)
    {
        await access.EnsureCanChangeHallAsync(User, request.HallId, coordinatorsToo: true, ct);
        var created = await service.CreateAsync(request, users.GetUserId(User), ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = HallsRoles.MaintenanceWriters)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<MaintenanceDto> Update(Guid id, MaintenanceRequest request, CancellationToken ct)
    {
        await access.EnsureCanChangeMaintenanceAsync(User, id, request.HallId, ct);
        return await service.UpdateAsync(id, request, ct);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = HallsRoles.MaintenanceWriters)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await access.EnsureCanChangeMaintenanceAsync(User, id, newHallId: null, ct);
        await service.DeleteAsync(id, ct);
        return NoContent();
    }
}

/// <summary>Lecturers assigned to offerings: Coordinator and Admin write.</summary>
[ApiController]
[Authorize]
[Route("api/v1/allocations")]
[Produces("application/json")]
public class AllocationsController(AllocationService service) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<AllocationDto>> List([FromQuery] AllocationQuery query, CancellationToken ct) =>
        service.ListAsync(query, ct);

    [HttpGet("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<AllocationDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPost]
    [Authorize(Roles = HallsRoles.AllocationWriters)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AllocationDto>> Create(AllocationRequest request, CancellationToken ct)
    {
        var created = await service.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = HallsRoles.AllocationWriters)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<AllocationDto> Update(Guid id, AllocationRequest request, CancellationToken ct) =>
        service.UpdateAsync(id, request, ct);

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = HallsRoles.AllocationWriters)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return NoContent();
    }
}

/// <summary>
/// When lecturers can teach. A lecturer edits their own list at /me/availability;
/// Coordinator and Admin can view and edit anyone's at /lecturers/{id}/availability.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1")]
[Produces("application/json")]
public class LecturerAvailabilityController(
    LecturerAvailabilityService service,
    UserManager<ApplicationUser> users) : ControllerBase
{
    private string UserId => users.GetUserId(User)
        ?? throw new UnauthorizedAccessException("The token has no user id.");

    [HttpGet("me/availability")]
    [Authorize(Roles = Roles.Lecturer)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<LecturerAvailabilityDto> GetMine(CancellationToken ct) =>
        await service.GetAsync(await service.GetLecturerIdForUserAsync(UserId, ct), ct);

    [HttpPut("me/availability")]
    [Authorize(Roles = Roles.Lecturer)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<LecturerAvailabilityDto> ReplaceMine(LecturerAvailabilityRequest request, CancellationToken ct) =>
        await service.ReplaceAsync(await service.GetLecturerIdForUserAsync(UserId, ct), request, ct);

    [HttpGet("lecturers/{lecturerId:guid}/availability")]
    [Authorize(Roles = HallsRoles.AllocationWriters)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<LecturerAvailabilityDto> Get(Guid lecturerId, CancellationToken ct) =>
        service.GetAsync(lecturerId, ct);

    [HttpPut("lecturers/{lecturerId:guid}/availability")]
    [Authorize(Roles = HallsRoles.AllocationWriters)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<LecturerAvailabilityDto> Replace(
        Guid lecturerId, LecturerAvailabilityRequest request, CancellationToken ct) =>
        service.ReplaceAsync(lecturerId, request, ct);
}

/// <summary>Who could teach an offering, best first: for Coordinator and Admin.</summary>
[ApiController]
[Authorize(Roles = HallsRoles.AllocationWriters)]
[Route("api/v1/offerings/{offeringId:guid}/lecturer-suggestions")]
[Produces("application/json")]
public class LecturerSuggestionsController(LecturerSuggestionService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IReadOnlyList<LecturerSuggestionDto>> Get(Guid offeringId, CancellationToken ct) =>
        service.GetAsync(offeringId, ct);
}

/// <summary>How busy each lecturer is in a semester: for Coordinator and Admin.</summary>
[ApiController]
[Authorize(Roles = HallsRoles.AllocationWriters)]
[Route("api/v1/workload")]
[Produces("application/json")]
public class WorkloadController(WorkloadService service) : ControllerBase
{
    /// <summary>Lecturers, those over or near their limit first.</summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<PagedResult<LecturerWorkloadDto>> List([FromQuery] WorkloadQuery query, CancellationToken ct) =>
        service.ListAsync(query, ct);

    /// <summary>The balance of work within each department.</summary>
    [HttpGet("balance")]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IReadOnlyList<DepartmentBalanceDto>> Balance([FromQuery] BalanceQuery query, CancellationToken ct) =>
        service.BalanceAsync(query, ct);
}
