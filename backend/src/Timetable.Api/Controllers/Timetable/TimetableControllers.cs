using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Timetable;
using Timetable.Api.Data;
using Timetable.Api.Services.Timetable;

namespace Timetable.Api.Controllers.Timetable;

/// <summary>
/// Weekly sessions (Member 3). Anyone signed in can read; Admin and Coordinator can change them.
/// A save that clashes returns 409 with every clash.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/sessions")]
[Produces("application/json")]
public class SessionsController(SessionService service, SessionNotifier notifier) : ControllerBase
{
    private string ActorId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new UnauthorizedAccessException("The token has no user id.");

    [HttpGet]
    public Task<PagedResult<SessionDto>> List([FromQuery] SessionQuery query, CancellationToken ct) =>
        service.ListAsync(query, ct);

    [HttpGet("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<SessionDto> Get(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    /// <summary>Checks a session for clashes and warnings without saving it.</summary>
    [HttpPost("validate")]
    [Authorize(Roles = TimetableRoles.Editors)]
    public Task<ClashCheckDto> Validate(SessionRequest request, CancellationToken ct) =>
        service.ValidateAsync(request, ct);

    [HttpPost]
    [Authorize(Roles = TimetableRoles.Editors)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SessionSavedDto>> Create(SessionRequest request, CancellationToken ct)
    {
        var outcome = await service.CreateAsync(request, ct);
        if (outcome.Saved is not { } saved) return ClashProblem(outcome.Clashes!);

        await notifier.AddedAsync(ActorId, saved.Session, ct);
        return CreatedAtAction(nameof(Get), new { id = saved.Id }, saved);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = TimetableRoles.Editors)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SessionSavedDto>> Update(Guid id, SessionRequest request, CancellationToken ct)
    {
        var before = await service.GetAsync(id, ct);
        var outcome = await service.UpdateAsync(id, request, ct);
        if (outcome.Saved is not { } saved) return ClashProblem(outcome.Clashes!);

        await notifier.ChangedAsync(ActorId, before, saved.Session, ct);
        return saved;
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = TimetableRoles.Editors)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var session = await service.GetAsync(id, ct);
        await service.DeleteAsync(id, ct);
        await notifier.RemovedAsync(ActorId, session, ct);
        return NoContent();
    }

    /// <summary>
    /// 409 in the API's ProblemDetails shape. "code" is the first clash's code;
    /// "clashes" and "warnings" list them all.
    /// </summary>
    private ObjectResult ClashProblem(ClashCheckDto check)
    {
        var first = check.HardClashes[0];
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status409Conflict,
            Title = "Timetable clash",
            Detail = check.HardClashes.Count == 1
                ? first.Message
                : $"{first.Message} ({check.HardClashes.Count} clashes in total.)",
            Instance = HttpContext.Request.Path
        };
        problem.Extensions["code"] = first.Code;
        problem.Extensions["clashes"] = check.HardClashes;
        problem.Extensions["warnings"] = check.Warnings;

        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status409Conflict,
            ContentTypes = { "application/problem+json" }
        };
    }
}

/// <summary>Dated classes in a date range, e.g. one week of a batch's timetable.</summary>
[ApiController]
[Authorize]
[Route("api/v1/occurrences")]
[Produces("application/json")]
public class OccurrencesController(SessionService service) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<OccurrenceDto>> List([FromQuery] OccurrenceQuery query, CancellationToken ct) =>
        service.ListOccurrencesAsync(query, ct);
}
