using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Exams;
using Timetable.Api.Domain.Common;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Exams;

namespace Timetable.Api.Controllers.Exams;

/// <summary>
/// CA exams (Member 2): find times, book rooms and seat the batch by index number.
/// The allocated lecturer or a coordinator schedules; admins and hall managers can look.
/// The seating PDF and the students' own exams (GET /me/exams) are Member 5's part.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/exams")]
[Produces("application/json")]
public sealed class ExamsController(
    ExamService service,
    UserManager<ApplicationUser> userManager) : ControllerBase
{
    private const string Schedulers = Roles.Lecturer + "," + Roles.Coordinator;
    private const string Readers = Roles.Lecturer + "," + Roles.Coordinator + "," + Roles.Admin;
    private const string ReadersOfOne = Readers + "," + Roles.HallManager;

    private ExamCaller Caller => new(
        userManager.GetUserId(User) ?? throw new UnauthorizedAccessException("The token has no user id."),
        User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToHashSet());

    /// <summary>The best times for an exam (up to 10), each with its rooms and index ranges. Nothing is booked.</summary>
    [HttpPost("options")]
    [Authorize(Roles = Schedulers)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<ExamOptionsDto> Options(ExamOptionsRequest request, CancellationToken ct) =>
        service.FindOptionsAsync(Caller, request, ct);

    /// <summary>Books the chosen time and rooms and seats the batch. 409 EXAM_CLASH if a room was taken meanwhile.</summary>
    [HttpPost]
    [Authorize(Roles = Schedulers)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExamBookedDto>> Book(BookExamRequest request, CancellationToken ct)
    {
        var result = await service.BookAsync(Caller, request, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Exam.Id }, result);
    }

    /// <summary>Coordinators and admins see every exam; lecturers see exams of their subjects.</summary>
    [HttpGet]
    [Authorize(Roles = Readers)]
    public Task<PagedResult<ExamSummaryDto>> List([FromQuery] ExamQuery query, CancellationToken ct) =>
        service.ListAsync(Caller, query, ct);

    /// <summary>One exam with its rooms and index ranges.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(Roles = ReadersOfOne)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<ExamDto> Get(Guid id, CancellationToken ct) => service.GetAsync(Caller, id, ct);

    /// <summary>Moves the exam to another time and rooms, picked from a new options search.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Roles = Schedulers)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<ExamBookedDto> Move(Guid id, MoveExamRequest request, CancellationToken ct) =>
        service.MoveAsync(Caller, id, request, ct);

    /// <summary>Cancels the exam and frees its rooms. The reason is shown to the students.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Roles = Schedulers)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ExamDto>> Cancel(Guid id, [FromQuery] string? reason, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > TextLimits.Reason)
        {
            ModelState.AddModelError(nameof(reason), $"Give a reason of up to {TextLimits.Reason} characters.");
            return ValidationProblem(ModelState);
        }

        return await service.CancelAsync(Caller, id, reason, ct);
    }
}
