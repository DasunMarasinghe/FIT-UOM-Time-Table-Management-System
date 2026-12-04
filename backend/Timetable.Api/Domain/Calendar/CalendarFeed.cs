using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Calendar;

/// <summary>
/// A private calendar subscription link (screens 29 My Profile and 37 Calendar Export).
/// Google Calendar or Outlook fetch the user's published timetable from
/// /calendar/{token}.ics without signing in, so the token is the only protection:
/// only its SHA-256 hash is stored, and the link is shown to the user once.
/// A user has at most one active feed; generating a new link revokes the old one.
/// </summary>
public class CalendarFeed : BaseEntity
{
    /// <summary>The ASP.NET Identity user id (AspNetUsers.Id).</summary>
    public string UserId { get; set; } = string.Empty;

    /// <summary>Hex SHA-256 hash of the secret token in the feed link.</summary>
    public string TokenHash { get; set; } = string.Empty;

    /// <summary>When a calendar app last fetched the feed.</summary>
    public DateTimeOffset? LastAccessedAt { get; set; }

    /// <summary>Set when the user generates a new link; the old link stops working.</summary>
    public DateTimeOffset? RevokedAt { get; set; }
}
