using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Timetable.Api.Common.Paging;
using Timetable.Api.Models;
using Timetable.Api.Services.Notifications;

namespace Timetable.Api.Controllers;

/// <summary>The signed-in user's own notices and notice settings (Member 5).</summary>
[ApiController]
[Authorize]
[Route("api/v1")]
[Produces("application/json")]
public sealed class NotificationsController(
    NotificationService notifications,
    UserManager<ApplicationUser> userManager) : ControllerBase
{
    private string UserId => userManager.GetUserId(User)
        ?? throw new UnauthorizedAccessException("The token has no user id.");

    [HttpGet("notifications")]
    public Task<PagedResult<NotificationDto>> List([FromQuery] NotificationQuery query, CancellationToken ct) =>
        notifications.ListAsync(UserId, query, ct);

    [HttpGet("notifications/unread-count")]
    public async Task<UnreadCountDto> UnreadCount(CancellationToken ct) =>
        new(await notifications.CountUnreadAsync(UserId, ct));

    [HttpPost("notifications/{id:guid}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken ct)
    {
        await notifications.MarkReadAsync(UserId, id, ct);
        return NoContent();
    }

    [HttpPost("notifications/read-all")]
    public async Task<MarkedReadDto> MarkAllRead(CancellationToken ct) =>
        new(await notifications.MarkAllReadAsync(UserId, ct));

    [HttpGet("me/notification-preferences")]
    public Task<NotificationPreferencesDto> GetPreferences(CancellationToken ct) =>
        notifications.GetPreferencesAsync(UserId, ct);

    [HttpPut("me/notification-preferences")]
    public Task<NotificationPreferencesDto> SavePreferences(NotificationPreferencesDto request, CancellationToken ct) =>
        notifications.SavePreferencesAsync(UserId, request, ct);
}

public sealed record UnreadCountDto(int Unread);

public sealed record MarkedReadDto(int Marked);
