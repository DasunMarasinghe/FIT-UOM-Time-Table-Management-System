using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Auth;

namespace Timetable.Api.Controllers.Auth;

[ApiController]
[Authorize(Roles = Roles.Admin)]
[Route("api/v1/security")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SecurityController(IKeycloakAdminClient admin, IOptions<KeycloakOptions> options,
    ILogger<SecurityController> logger) : ControllerBase
{
    [HttpGet("{view}")]
    public async Task<IActionResult> List(string view, [FromQuery, Range(1, 100000)] int page = 1,
        CancellationToken ct = default)
    {
        if (!options.Value.Enabled || view is not ("sessions" or "logins")) return NotFound();
        try
        {
            int offset = (page - 1) * 10;
            return view == "sessions"
                ? Slice(await admin.SessionsAsync(offset, ct))
                : Slice(await admin.LoginsAsync(offset, ct));
        }
        catch (KeycloakUserException) { return Unavailable(); }
    }

    private IActionResult Slice<T>(T[] rows) => Ok(new { items = rows.Take(10), hasNext = rows.Length > 10 });

    [HttpDelete("sessions/{userId:guid}/{sessionId:guid}")]
    public async Task<IActionResult> End(Guid userId, Guid sessionId, CancellationToken ct)
    {
        if (!options.Value.Enabled) return NotFound();
        try
        {
            if (!await admin.EndSessionAsync(userId, sessionId, ct)) return NotFound();
            logger.LogInformation("Administrator {Actor} ended a timetable session for Keycloak user {Subject}",
                User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, userId);
            return NoContent();
        }
        catch (KeycloakUserException) { return Unavailable(); }
    }

    private ObjectResult Unavailable() => Problem(statusCode: 503,
        detail: "Could not reach Keycloak. Check the realm configuration and service account permissions.");
}
