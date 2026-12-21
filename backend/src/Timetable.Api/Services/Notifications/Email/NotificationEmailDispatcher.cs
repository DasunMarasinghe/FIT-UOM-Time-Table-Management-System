using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Timetable.Api.Data;
using Timetable.Api.Domain.Common;
using Timetable.Api.Domain.Notifications;

namespace Timetable.Api.Services.Notifications.Email;

/// <summary>
/// Emails a copy of each PENDING notice, one batch at a time. Runs in the background worker;
/// the request that created the notice never waits for SMTP.
/// Rules: skip users who turned email off, users without an address, and notices older than
/// MaxAgeHours; a failed send is retried on later runs, and after 3 failures it is marked FAILED.
/// </summary>
public sealed class NotificationEmailDispatcher(
    ApplicationDbContext db,
    IEmailSender sender,
    IOptions<EmailOptions> options,
    TimeProvider clock,
    ILogger<NotificationEmailDispatcher> logger)
{
    public const int MaxAttempts = 3;
    public const int BatchSize = 50;

    /// <summary>
    /// Handles up to <see cref="BatchSize"/> pending notices. Returns how many are finished
    /// (sent, skipped or failed for good).
    /// </summary>
    public async Task<int> DispatchBatchAsync(CancellationToken ct)
    {
        var pending = await db.Notifications
            .Where(n => n.EmailStatus == EmailStatus.Pending)
            .OrderBy(n => n.Id) // UUID v7: oldest first
            .Take(BatchSize)
            .ToListAsync(ct);

        if (pending.Count == 0)
        {
            return 0;
        }

        var userIds = pending.Select(n => n.UserId).Distinct().ToList();
        var users = await db.Users
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Email, u.FullName })
            .ToDictionaryAsync(u => u.Id, ct);
        var emailOff = (await db.NotificationPreferences
                .Where(p => userIds.Contains(p.UserId) && !p.EmailEnabled)
                .Select(p => p.UserId)
                .ToListAsync(ct))
            .ToHashSet();

        var o = options.Value;
        var now = clock.GetUtcNow();
        var oldest = now.AddHours(-o.MaxAgeHours);

        foreach (var notice in pending)
        {
            users.TryGetValue(notice.UserId, out var user);

            if (emailOff.Contains(notice.UserId) || string.IsNullOrWhiteSpace(user?.Email) || notice.CreatedAt < oldest)
            {
                notice.EmailStatus = EmailStatus.Skipped;
            }
            else
            {
                try
                {
                    await sender.SendAsync(new EmailMessage(user.Email, user.FullName, notice.Title, BodyFor(notice, o)), ct);
                    notice.EmailStatus = EmailStatus.Sent;
                    notice.EmailedAt = now;
                    notice.EmailError = null;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    notice.EmailAttempts++;
                    notice.EmailError = ex.Message.Length > TextLimits.EmailError ? ex.Message[..TextLimits.EmailError] : ex.Message;
                    if (notice.EmailAttempts >= MaxAttempts)
                    {
                        notice.EmailStatus = EmailStatus.Failed;
                    }

                    logger.LogWarning(ex, "Could not email notification {Id} (attempt {Attempt})", notice.Id, notice.EmailAttempts);
                }
            }

            // Save after each one, so a crash never sends the same email twice.
            await db.SaveChangesAsync(ct);
        }

        // Failed sends stay PENDING for a retry on the next run, so they are not counted here;
        // otherwise a batch of failing emails would be retried in a tight loop.
        return pending.Count(n => n.EmailStatus != EmailStatus.Pending);
    }

    private static string BodyFor(Notification notice, EmailOptions o)
    {
        var text = notice.Body;
        if (!string.IsNullOrEmpty(notice.Link))
        {
            text += $"\n\nOpen: {o.AppBaseUrl.TrimEnd('/')}{notice.Link}";
        }

        return text + "\n\nYou can turn these emails off in My Profile > Notification preferences.\n— UOM FIT Timetable";
    }
}

/// <summary>Runs the dispatcher every PollSeconds while the API is running.</summary>
public sealed class NotificationEmailWorker(
    IServiceScopeFactory scopes,
    IOptions<EmailOptions> options,
    ILogger<NotificationEmailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(5, options.Value.PollSeconds)));

        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var dispatcher = scope.ServiceProvider.GetRequiredService<NotificationEmailDispatcher>();

                // Keep going while there are full batches waiting.
                while (await dispatcher.DispatchBatchAsync(stoppingToken) == NotificationEmailDispatcher.BatchSize)
                {
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The database may be down for a moment; try again on the next tick.
                logger.LogError(ex, "The notification email run failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
