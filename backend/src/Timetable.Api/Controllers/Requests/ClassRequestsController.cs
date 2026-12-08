using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Requests;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Requests;

namespace Timetable.Api.Controllers.Requests;

/// <summary>
/// Extra, makeup and revision class requests (Member 5).
/// Lecturers and student representatives ask; coordinators (and admins) decide.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/class-requests")]
[Produces("application/json")]
public sealed class ClassRequestsController(
    ClassRequestService service,
    UserManager<ApplicationUser> userManager) : ControllerBase
{
    private const string Requesters = Roles.Lecturer + "," + Roles.StudentRep;
    private const string Approvers = Roles.Coordinator + "," + Roles.Admin;

    private Caller Caller => new(
        userManager.GetUserId(User) ?? throw new UnauthorizedAccessException("The token has no user id."),
        User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToHashSet());

    /// <summary>Approvers see every request; everyone else sees their own.</summary>
    [HttpGet]
    public Task<PagedResult<ClassRequestDto>> List([FromQuery] ClassRequestQuery query, CancellationToken ct) =>
        service.ListAsync(Caller, query, ct);

    [HttpGet("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ClassRequestDto> Get(Guid id, CancellationToken ct) => service.GetAsync(Caller, id, ct);

    /// <summary>Submits a request. The response includes a clash preview (warnings only; nothing is booked yet).</summary>
    [HttpPost]
    [Authorize(Roles = Requesters)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ClassRequestResultDto>> Submit(SubmitClassRequest request, CancellationToken ct)
    {
        var result = await service.SubmitAsync(Caller, request, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Request.Id }, result);
    }

    /// <summary>
    /// Approves. On the last approval the class is booked, or the request becomes NEEDS_NEW_TIME
    /// with the clashes in "check" if the slot was taken meanwhile.
    /// </summary>
    [HttpPost("{id:guid}/approve")]
    [Authorize(Roles = Approvers)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<ClassRequestResultDto> Approve(Guid id, ApproveRequest request, CancellationToken ct) =>
        service.ApproveAsync(Caller, id, request, ct);

    [HttpPost("{id:guid}/reject")]
    [Authorize(Roles = Approvers)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<ClassRequestDto> Reject(Guid id, RejectRequest request, CancellationToken ct) =>
        service.RejectAsync(Caller, id, request, ct);

    /// <summary>The requester picks a new time (or hall), usually after NEEDS_NEW_TIME.</summary>
    [HttpPut("{id:guid}/time")]
    [Authorize(Roles = Requesters)]
    public Task<ClassRequestResultDto> ChangeTime(Guid id, ChangeRequestTime request, CancellationToken ct) =>
        service.ChangeTimeAsync(Caller, id, request, ct);

    /// <summary>The requester withdraws a request that is not decided yet.</summary>
    [HttpPost("{id:guid}/cancel")]
    [Authorize(Roles = Requesters)]
    public Task<ClassRequestDto> Cancel(Guid id, CancellationToken ct) => service.CancelAsync(Caller, id, ct);
}
