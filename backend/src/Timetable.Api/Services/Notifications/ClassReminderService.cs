using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Notifications;
using Timetable.Api.Services.Timetable;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Services.Notifications;

/// <summary>The "Reminders" section of configuration.</summary>
public sealed class ReminderOptions
{
    public const string Section = "Reminders";

    /// <summary>Turns the background job on or off (off in the integration tests).</summary>
    public bool WorkerEnabled { get; set; } = true;

    /// <summary>How long before a class starts the notice is sent.</summary>
    public int LeadMinutes { get; set; } = 60;

    /// <summary>How often the job looks for classes that are about to start.</summary>
    public int PollSeconds { get; set; } = 60;
}

public sealed record ReminderRun(int Classes, int Notices);

/// <summary>
/// Sends "class starts soon" notices (Member 5): to the lecturer and to the batch, for every
/// class that starts within the lead time. Cancelled classes, classes already started and
/// classes of a DRAFT semester get none. A user who switched class reminders off gets none
/// (the notification service checks that). Each class is reminded once per start time.
/// </summary>
public sealed class ClassReminderService(
    ApplicationDbContext db,
    INotificationService notifications,
    IOptions<ReminderOptions> options,
    TimeProvider clock,
    ILogger<ClassReminderService> logger)
{
    private const int MaxClassesPerRun = 200;

    public async Task<ReminderRun> SendDueAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var until = now.AddMinutes(options.Value.LeadMinutes);

        var due = await TimetableQueries.LiveOccurrences(db)
            .Where(o => o.StartsAt > now && o.StartsAt <= until
                        && o.Status != OccurrenceStatus.Cancelled
                        && o.Session.Offering.Semester.Status != SemesterStatus.Draft
                        && !db.ClassReminders.Any(r => r.OccurrenceId == o.Id && r.StartsAt == o.StartsAt))
            .OrderBy(o => o.StartsAt)
            .Take(MaxClassesPerRun)
            .Select(o => new
            {
                o.Id, o.StartsAt, o.BatchId, o.IsOnline, BatchName = o.Batch.Name, HallName = o.Hall.Name,
                SubjectCode = o.Session.Offering.Subject.Code, o.Session.SessionType,
                LecturerUserId = o.Lecturer.UserId,
            })
            .ToListAsync(ct);

        var classes = 0;
        var notices = 0;
        foreach (var c in due)
        {
            // Mark it first: a crash then skips one reminder instead of sending it twice.
            var marker = new ClassReminder { OccurrenceId = c.Id, StartsAt = c.StartsAt };
            db.ClassReminders.Add(marker);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // Another instance just did this one.
                db.Entry(marker).State = EntityState.Detached;
                continue;
            }

            var recipients = await db.Users.Where(u => u.BatchId == c.BatchId).Select(u => u.Id).ToListAsync(ct);
            if (c.LecturerUserId is { } lecturerUserId)
            {
                recipients.Add(lecturerUserId);
            }

            var time = TimeOnly.FromDateTime(SriLankaTime.ToLocal(c.StartsAt)).ToString("HH:mm");
            var where = c.IsOnline ? "online" : $"in {c.HallName}";
            marker.NoticesSent = await notifications.NotifyAsync(
                recipients,
                NotificationType.ClassReminder,
                $"{c.SubjectCode} starts at {time}",
                $"{c.SubjectCode} {c.SessionType.ToString().ToLowerInvariant()} for {c.BatchName} starts at {time} {where}.",
                "/timetable",
                actorUserId: null,
                ct);
            await db.SaveChangesAsync(ct);

            classes++;
            notices += marker.NoticesSent;
        }

        if (classes > 0)
        {
            logger.LogInformation("Sent {Notices} class reminders for {Classes} classes", notices, classes);
        }

        return new ReminderRun(classes, notices);
    }
}

/// <summary>Runs the reminder job every PollSeconds while the API is running.</summary>
public sealed class ClassReminderWorker(
    IServiceScopeFactory scopes,
    IOptions<ReminderOptions> options,
    ILogger<ClassReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(10, options.Value.PollSeconds)));

        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<ClassReminderService>().SendDueAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The database may be down for a moment; try again on the next tick.
                logger.LogError(ex, "The class reminder run failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
