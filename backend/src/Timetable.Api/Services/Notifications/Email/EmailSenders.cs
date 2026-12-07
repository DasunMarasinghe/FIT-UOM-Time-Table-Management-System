using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Timetable.Api.Services.Notifications.Email;

public sealed record EmailMessage(string ToAddress, string ToName, string Subject, string TextBody);

public interface IEmailSender
{
    /// <summary>Sends one email; throws when it could not be sent.</summary>
    Task SendAsync(EmailMessage message, CancellationToken ct);
}

/// <summary>Sends through an SMTP server with MailKit (Mailpit locally, the university server later).</summary>
public sealed class SmtpEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        var o = options.Value;

        var mime = new MimeMessage();
        mime.From.Add(new MailboxAddress(o.FromName, o.FromAddress));
        mime.To.Add(new MailboxAddress(message.ToName, message.ToAddress));
        mime.Subject = message.Subject;
        mime.Body = new TextPart("plain") { Text = message.TextBody };

        using var client = new SmtpClient();
        var host = o.Host ?? throw new InvalidOperationException("Email:Host is not set.");
        await client.ConnectAsync(host, o.Port,
            o.UseTls ? SecureSocketOptions.Auto : SecureSocketOptions.None, ct);

        if (!string.IsNullOrEmpty(o.Username))
        {
            await client.AuthenticateAsync(o.Username, o.Password ?? string.Empty, ct);
        }

        // MailKit 5 sends a SendRequest instead of the message itself.
        await client.SendAsync(new SendRequest(mime), ct);
        await client.DisconnectAsync(true, ct);
    }
}

/// <summary>Used when no SMTP host is configured: writes the email to the log instead.</summary>
public sealed class LoggingEmailSender(ILogger<LoggingEmailSender> logger) : IEmailSender
{
    public Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        logger.LogInformation("Email (not sent, no SMTP host set) to {To}: {Subject}", message.ToAddress, message.Subject);
        return Task.CompletedTask;
    }
}
