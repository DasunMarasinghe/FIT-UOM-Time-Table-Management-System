using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Contracts.Student;
using Timetable.Api.Contracts.Timetable;
using Timetable.Api.Data;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Timetable;
using Timetable.Api.Validators.Timetable;

namespace Timetable.Api.Controllers.Student;

/// <summary>
/// The signed-in student's own data. Only students and student
/// representatives can call these endpoints, and
/// a student can only ever see the timetable of the batch on their own account.
/// </summary>
[ApiController]
[Authorize(Roles = Roles.Student + "," + Roles.StudentRep)]
[Route("api/v1/student")]
[Produces("application/json")]
public sealed class StudentController(
    ApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    SessionService sessions) : ControllerBase
{
    [HttpGet("profile")]
    public async Task<ActionResult<StudentProfileDto>> Profile(CancellationToken ct)
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Unauthorized();

        var batch = user.BatchId is { } batchId
            ? await db.Batches.AsNoTracking()
                .Where(b => b.Id == batchId)
                .Select(b => new { b.Id, b.Name, b.IntakeYear, Programme = b.DegreeProgramme.Name })
                .FirstOrDefaultAsync(ct)
            : null;

        return new StudentProfileDto(
            user.FullName,
            user.Email ?? string.Empty,
            batch?.Id,
            batch?.Name,
            batch?.Programme,
            batch?.IntakeYear);
    }

    /// <summary>Classes of the student's own batch between two Sri Lanka dates (both inclusive).</summary>
    [HttpGet("occurrences")]
    public async Task<ActionResult<IReadOnlyList<OccurrenceDto>>> Occurrences(
        [FromQuery] StudentTimetableQuery query, CancellationToken ct)
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Unauthorized();

        if (user.BatchId is not { } batchId) return Ok(Array.Empty<OccurrenceDto>());

        var classes = await sessions.ListOccurrencesAsync(
            new OccurrenceQuery { From = query.From, To = query.To, BatchId = batchId }, ct);

        return Ok(classes);
    }
}
