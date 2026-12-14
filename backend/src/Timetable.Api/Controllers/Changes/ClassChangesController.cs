using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Changes;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Changes;
using Timetable.Api.Services.Requests;

namespace Timetable.Api.Controllers.Changes;

/// <summary>Changes to single dated classes, and their history (Member 5).</summary>
[ApiController]
[Authorize]
[Route("api/v1")]
[Produces("application/json")]
public sealed class ClassChangesController(
    ClassChangeService service,
    MaintenanceRelocationService maintenance,
    UserManager<ApplicationUser> userManager) : ControllerBase
{
    private const string Teachers = Roles.Admin + "," + Roles.Coordinator + "," + Roles.Lecturer;

    private Caller Caller => new(
        userManager.GetUserId(User) ?? throw new UnauthorizedAccessException("The token has no user id."),
        User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToHashSet());

    [HttpPost("occurrences/{id:guid}/cancel")]
    [Authorize(Roles = Teachers)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<ClassChangeResultDto> Cancel(Guid id, CancelClassRequest request, CancellationToken ct) =>
        service.CancelAsync(Caller, id, request, ct);

    /// <summary>A new date or time. On a clash: 409 with "clashes" and "suggestions" (other free times).</summary>
    [HttpPost("occurrences/{id:guid}/reschedule")]
    [Authorize(Roles = Teachers)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ClassChangeResultDto>> Reschedule(
        Guid id, RescheduleClassRequest request, CancellationToken ct) =>
        ToResponse(await service.RescheduleAsync(Caller, id, request, ct));

    /// <summary>Another hall at the same time. Hall managers may move classes out of their own halls.</summary>
    [HttpPost("occurrences/{id:guid}/relocate")]
    [Authorize(Roles = Teachers + "," + Roles.HallManager)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ClassChangeResultDto>> Relocate(
        Guid id, RelocateClassRequest request, CancellationToken ct) =>
        ToResponse(await service.RelocateAsync(Caller, id, request, ct));

    /// <summary>
    /// Moves the classes hit by a hall closure to the halls its relocation plan proposes.
    /// Classes with no free hall stay and are listed; send occurrenceIds to move only some.
    /// </summary>
    [HttpPost("maintenance/{id:guid}/relocate-classes")]
    [Authorize(Roles = Roles.Admin + "," + Roles.Coordinator + "," + Roles.HallManager)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ApplyRelocationResultDto> RelocateClasses(
        Guid id, ApplyRelocationRequest request, CancellationToken ct) =>
        maintenance.ApplyAsync(Caller, id, request, ct);

    /// <summary>Newest first. Coordinators see all; others see their classes, batch or halls.</summary>
    [HttpGet("session-changes")]
    public Task<PagedResult<SessionChangeDto>> List([FromQuery] SessionChangeQuery query, CancellationToken ct) =>
        service.ListAsync(Caller, query, ct);

    private ActionResult<ClassChangeResultDto> ToResponse(ClassChangeOutcome outcome)
    {
        if (outcome.Saved is { } saved)
        {
            return saved;
        }

        // The same ProblemDetails shape as /sessions clashes, plus "suggestions".
        var check = outcome.Clashes!;
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status409Conflict,
            Title = "Timetable clash",
            Detail = check.HardClashes[0].Message,
            Instance = HttpContext.Request.Path,
        };
        problem.Extensions["code"] = check.HardClashes[0].Code;
        problem.Extensions["clashes"] = check.HardClashes;
        problem.Extensions["warnings"] = check.Warnings;
        problem.Extensions["suggestions"] = outcome.Suggestions;

        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status409Conflict,
            ContentTypes = { "application/problem+json" },
        };
    }
}
