using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Data;
using Timetable.Api.Domain.Calendar;
using Timetable.Api.Services.Me;
using Timetable.Api.Services.Requests;
using Timetable.Application.Calendar;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Services.Calendar;

/// <summary>
/// Private calendar subscription links and the .ics file behind them (Member 5; screen 37).
/// Calendar apps cannot sign in, so the secret in the link is the only protection: only its
/// hash is stored, and a new link replaces the old one.
/// </summary>
public sealed class CalendarFeedService(ApplicationDbContext db, MyTimetableService timetable, TimeProvider clock)
{
    /// <summary>How far back and ahead the file goes, so it stays small as years pass.</summary>
    private const int DaysBack = 90;
    private const int DaysAhead = 365;

    public Task<CalendarFeed?> ActiveAsync(string userId, CancellationToken ct) =>
        db.CalendarFeeds.AsNoTracking()
            .FirstOrDefaultAsync(f => f.UserId == userId && f.RevokedAt == null, ct);

    /// <summary>Revokes any old link and returns the new secret. It cannot be read again.</summary>
    public async Task<string> CreateAsync(string userId, CancellationToken ct)
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

        // Two steps in one transaction: the old row must be revoked before the new one is
        // added, because only one feed per user may be active.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await RevokeAsync(userId, ct);
        db.CalendarFeeds.Add(new CalendarFeed { UserId = userId, TokenHash = Hash(token) });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return token;
    }

    public async Task RevokeAsync(string userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await db.CalendarFeeds
            .Where(f => f.UserId == userId && f.RevokedAt == null)
            .ExecuteUpdateAsync(f => f
                .SetProperty(x => x.RevokedAt, now)
                .SetProperty(x => x.UpdatedAt, now), ct);
    }

    /// <summary>The file for a secret link, or null if the link is unknown or revoked.</summary>
    public async Task<string?> ReadByTokenAsync(string token, CancellationToken ct)
    {
        var hash = Hash(token);
        var feed = await db.CalendarFeeds.FirstOrDefaultAsync(f => f.TokenHash == hash && f.RevokedAt == null, ct);
        if (feed is null)
        {
            return null;
        }

        // A locked account must not keep receiving the timetable.
        var now = clock.GetUtcNow();
        var locked = await db.Users.AnyAsync(u => u.Id == feed.UserId && u.LockoutEnd > now, ct);
        if (locked)
        {
            return null;
        }

        feed.LastAccessedAt = now;
        await db.SaveChangesAsync(ct);

        return await BuildAsync(feed.UserId, ct);
    }

    /// <summary>The user's published classes as an iCalendar file.</summary>
    public async Task<string> BuildAsync(string userId, CancellationToken ct)
    {
        var roles = await (from userRole in db.UserRoles
                           join role in db.Roles on userRole.RoleId equals role.Id
                           where userRole.UserId == userId
                           select role.Name!)
            .ToListAsync(ct);
        var audience = await timetable.ResolveAsync(new Caller(userId, roles.ToHashSet()), ct);

        var today = DateOnly.FromDateTime(SriLankaTime.ToLocal(clock.GetUtcNow()));
        var classes = await timetable.ClassesAsync(
            audience, today.AddDays(-DaysBack), today.AddDays(DaysAhead), ct);

        var events = classes.Select(c =>
        {
            var cancelled = c.Status == OccurrenceStatus.Cancelled;
            var group = c.GroupNumber is { } number ? $" (G{number})" : "";
            var details = new List<string> { c.SubjectName, $"{c.LecturerName} · {c.BatchName}{group}" };
            if (c.Change is { } change)
            {
                details.Add($"Changed: {change.Reason}");
            }

            return new IcsEvent(
                $"{c.OccurrenceId}@uom-fit-timetable",
                SriLankaTime.ToUtc(c.Date, c.StartTime),
                SriLankaTime.ToUtc(c.Date, c.EndTime),
                $"{(cancelled ? "CANCELLED: " : "")}{c.SubjectCode} {c.SessionType.ToString().ToLowerInvariant()}{group}",
                c.IsOnline ? "Online" : c.HallName,
                string.Join('\n', details),
                cancelled,
                c.Change?.ChangedAt);
        });

        return IcsWriter.Write("UOM FIT Timetable", events, clock.GetUtcNow());
    }

    private static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
