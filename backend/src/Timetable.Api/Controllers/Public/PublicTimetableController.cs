using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timetable.Api.Contracts.Me;
using Timetable.Api.Services.Me;

namespace Timetable.Api.Controllers.Public;

/// <summary>The public timetable display (Member 5; screen 33). No sign-in.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/v1/public")]
public class PublicTimetableController(MyTimetableService timetable) : ControllerBase
{
    /// <summary>One day's published classes, by default today's.</summary>
    [HttpGet("timetable")]
    public Task<PublicTimetableDto> Day(
        [FromQuery] DateOnly? date, [FromQuery] Guid? batchId, CancellationToken ct) =>
        timetable.GetPublicDayAsync(date, batchId, ct);
}
