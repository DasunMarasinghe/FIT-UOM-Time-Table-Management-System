namespace Timetable.Api.Domain.Common;

/// <summary>
/// Lengths of free-text columns. The database column, the request validator and any code that
/// shortens text all use these, so they cannot drift apart.
/// </summary>
public static class TextLimits
{
    /// <summary>A reason, purpose or comment a person types (class changes, closures, requests, cancellations).</summary>
    public const int Reason = 500;

    /// <summary>A short note, e.g. why a lecturer is unavailable.</summary>
    public const int Note = 300;

    /// <summary>The text of a notification.</summary>
    public const int NoticeBody = 2000;

    /// <summary>A link stored with a notification.</summary>
    public const int Link = 500;

    /// <summary>The error text kept when sending a notification email fails.</summary>
    public const int EmailError = 500;
}
