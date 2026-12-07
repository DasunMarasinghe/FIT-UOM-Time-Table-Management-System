namespace Timetable.Api.Services.Notifications.Email;

/// <summary>
/// The "Email" section of configuration. With no Host set, emails are only written to the log,
/// so the API runs without an SMTP server. Local testing: Host=localhost, Port=1025 (Mailpit).
/// Real servers: keep the username and password in user secrets or environment variables.
/// </summary>
public sealed class EmailOptions
{
    public const string Section = "Email";

    /// <summary>Turns the background sender on or off (off in the integration tests).</summary>
    public bool WorkerEnabled { get; set; } = true;

    public string? Host { get; set; }

    public int Port { get; set; } = 1025;

    /// <summary>Use TLS (STARTTLS or SSL) when the server offers it. Off for Mailpit.</summary>
    public bool UseTls { get; set; }

    public string? Username { get; set; }

    public string? Password { get; set; }

    public string FromAddress { get; set; } = "timetable@fit.uom.local";

    public string FromName { get; set; } = "UOM FIT Timetable";

    /// <summary>The frontend address, used to turn a notice's Link into a full URL.</summary>
    public string AppBaseUrl { get; set; } = "http://localhost:5173";

    /// <summary>How often the sender looks for new notices.</summary>
    public int PollSeconds { get; set; } = 30;

    /// <summary>Notices older than this are not emailed (for example after a long outage).</summary>
    public int MaxAgeHours { get; set; } = 48;
}
