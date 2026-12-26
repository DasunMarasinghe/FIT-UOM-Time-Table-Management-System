using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Contracts.Timetable;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Notifications;
using Timetable.Api.Services.Notifications;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Services.Timetable;

/// <summary>
/// Tells people when a coordinator or admin adds, changes or deletes a weekly session: the batch,
/// the lecturer (old and new) and the managers of the halls. Only for the ACTIVE semester: a DRAFT
/// timetable is still being planned, and a notice for every step of that would be noise.
///
/// Called by SessionsController, not SessionService, because class requests and CA exams also save
/// sessions and send their own notices.
/// </summary>
public sealed class SessionNotifier(ApplicationDbContext db, INotificationService notifications)
{
    public Task AddedAsync(string actorId, SessionDto session, CancellationToken ct) =>
        SendAsync(actorId, [session], $"New {session.SubjectCode} class",
            $"{Subject(session)}: {Describe(session)}.", ct);

    public Task ChangedAsync(string actorId, SessionDto before, SessionDto after, CancellationToken ct)
    {
        var (old, now) = (Describe(before), Describe(after));
        return old == now
            ? Task.CompletedTask
            : SendAsync(actorId, [before, after], $"{after.SubjectCode} timetable changed",
                $"{Subject(after)} changed from {old} to {now}.", ct);
    }

    public Task RemovedAsync(string actorId, SessionDto session, CancellationToken ct) =>
        SendAsync(actorId, [session], $"{session.SubjectCode} class removed",
            $"{Subject(session)} is no longer held: {Describe(session)}.", ct);

    private async Task SendAsync(
        string actorId, IReadOnlyList<SessionDto> versions, string title, string body, CancellationToken ct)
    {
        var semesterId = versions[0].SemesterId;
        if (!await db.Semesters.AnyAsync(s => s.Id == semesterId && s.Status == SemesterStatus.Active, ct)) return;

        var batchId = versions[0].BatchId;
        var lecturerIds = versions.Select(v => v.LecturerId).Distinct().ToList();
        var hallIds = versions.Select(v => v.HallId).Distinct().ToList();

        var recipients = await db.Users.Where(u => u.BatchId == batchId).Select(u => u.Id).ToListAsync(ct);
        recipients.AddRange(await db.Lecturers
            .Where(l => lecturerIds.Contains(l.Id) && l.UserId != null).Select(l => l.UserId!).ToListAsync(ct));
        recipients.AddRange(await db.Halls
            .Where(h => hallIds.Contains(h.Id) && h.Building.ManagerId != null)
            .Select(h => h.Building.ManagerId!).ToListAsync(ct));

        await notifications.NotifyAsync(
            recipients, NotificationType.TimetableChange, title, body, "/timetable", actorId, ct);
    }

    private static string Subject(SessionDto s) =>
        $"{s.SubjectCode} for {s.BatchName}{(s.GroupNumber is { } group ? $" (G{group})" : "")}";

    /// <summary>For example "every Monday, 08:15–10:15, Hall 03, with Dr. Nadeesha Perera".</summary>
    private static string Describe(SessionDto s)
    {
        var day = s.Recurrence switch
        {
            Recurrence.Once when s.OnceDate is { } date => date.ToString("ddd d MMM", CultureInfo.InvariantCulture),
            Recurrence.Weekly => $"every {s.DayOfWeek}",
            _ => $"{s.DayOfWeek} in {NameOf(s.Recurrence)}",
        };
        return string.Create(CultureInfo.InvariantCulture,
            $"{day}, {s.StartTime:HH:mm}–{s.EndTime:HH:mm}, {(s.IsOnline ? "online" : s.HallName)}, with {s.LecturerName}");
    }

    /// <summary>OddWeeks -> "odd weeks".</summary>
    private static string NameOf(Recurrence recurrence) =>
        Data.Conventions.NameCase.ToSnakeCase(recurrence.ToString()).Replace('_', ' ');
}
