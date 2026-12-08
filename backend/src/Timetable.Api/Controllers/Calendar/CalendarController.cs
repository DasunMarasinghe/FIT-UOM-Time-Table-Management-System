using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timetable.Api.Services.Calendar;

namespace Timetable.Api.Controllers.Calendar;

/// <param name="Active">Whether a subscription link exists.</param>
public record CalendarFeedStatusDto(bool Active, DateTimeOffset? CreatedAt, DateTimeOffset? LastAccessedAt);

/// <param name="Path">Put the site's address in front. It is shown only this once.</param>
public record CalendarFeedLinkDto(string Path);

/// <summary>Calendar export (Member 5; screen 37).</summary>
[ApiController]
[Authorize]
public class CalendarController(CalendarFeedService feeds) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet("api/v1/me/calendar-feed")]
    public async Task<CalendarFeedStatusDto> Status(CancellationToken ct)
    {
        var feed = await feeds.ActiveAsync(UserId, ct);
        return new CalendarFeedStatusDto(feed is not null, feed?.CreatedAt, feed?.LastAccessedAt);
    }

    /// <summary>A new subscription link. Any earlier link stops working.</summary>
    [HttpPost("api/v1/me/calendar-feed")]
    public async Task<CalendarFeedLinkDto> Create(CancellationToken ct) =>
        new($"/calendar/{await feeds.CreateAsync(UserId, ct)}.ics");

    [HttpDelete("api/v1/me/calendar-feed")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Revoke(CancellationToken ct)
    {
        await feeds.RevokeAsync(UserId, ct);
        return NoContent();
    }

    /// <summary>The "Download .ics" button: a one-off copy of my timetable.</summary>
    [HttpGet("api/v1/me/calendar.ics")]
    public async Task<IActionResult> Download(CancellationToken ct) =>
        Calendar(await feeds.BuildAsync(UserId, ct), "my-timetable.ics");

    /// <summary>What Google Calendar or Outlook fetch. No sign-in: the secret link is the key.</summary>
    [AllowAnonymous]
    [HttpGet("calendar/{token}.ics")]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Subscribe(string token, CancellationToken ct) =>
        await feeds.ReadByTokenAsync(token, ct) is { } file ? Calendar(file, fileName: null) : NotFound();

    private FileContentResult Calendar(string content, string? fileName)
    {
        // A private timetable: shared caches must not keep it.
        Response.Headers.CacheControl = "private, no-store";
        var result = File(Encoding.UTF8.GetBytes(content), "text/calendar; charset=utf-8");
        result.FileDownloadName = fileName ?? string.Empty;
        return result;
    }
}
