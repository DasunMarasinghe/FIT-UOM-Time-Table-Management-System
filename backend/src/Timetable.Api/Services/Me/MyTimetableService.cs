using Microsoft.EntityFrameworkCore;
using Timetable.Api.Contracts.Me;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Domain.Requests;
using Timetable.Api.Services.Requests;
using Timetable.Api.Services.Timetable;
using Timetable.Domain.Timetable;
using OccurrenceRow = Timetable.Api.Domain.Timetable.Occurrence;

namespace Timetable.Api.Services.Me;

/// <summary>Which classes to load: one lecturer's, one batch's, or those in a manager's halls.</summary>
public sealed record Audience(
    TimetableView View, Guid? LecturerId = null, Guid? BatchId = null, string? HallManagerId = null);

/// <summary>
/// The personal timetable (Member 5; FR-35, AD-04, SD-04). The one place that turns dated
/// classes and their change history into what a person should see, so dashboards, the calendar
/// feed and the public display can reuse it. DRAFT semesters are not published, so never shown.
/// </summary>
public sealed class MyTimetableService(ApplicationDbContext db, TimeProvider clock)
{
    private static readonly TimeSpan RecentChange = TimeSpan.FromHours(48);

    /// <summary>How many days ahead the "next class" is looked for.</summary>
    private const int NextClassLookaheadDays = 14;

    private DateOnly Today => DateOnly.FromDateTime(SriLankaTime.ToLocal(clock.GetUtcNow()));

    /// <summary>Lecturers see their own classes, hall managers their halls, everyone else their batch.</summary>
    /// <param name="preferHalls">Someone who teaches and manages halls asks for the halls.</param>
    public async Task<Audience> ResolveAsync(Caller caller, CancellationToken ct, bool preferHalls = false)
    {
        var skipLecturer = preferHalls && caller.Roles.Contains(Roles.HallManager);
        if (!skipLecturer && caller.Roles.Contains(Roles.Lecturer) && await LecturerAsync(caller, ct) is { } lecturer)
        {
            return lecturer;
        }

        if (caller.Roles.Contains(Roles.HallManager)
            && await db.Buildings.AnyAsync(b => b.ManagerId == caller.UserId, ct))
        {
            return new Audience(TimetableView.Halls, HallManagerId: caller.UserId);
        }

        return await BatchAsync(caller, ct);
    }

    /// <summary>Null when the account is not linked to a lecturer record.</summary>
    public async Task<Audience?> LecturerAsync(Caller caller, CancellationToken ct)
    {
        var id = await db.Lecturers.Where(l => l.UserId == caller.UserId)
            .Select(l => (Guid?)l.Id).FirstOrDefaultAsync(ct);
        return id is null ? null : new Audience(TimetableView.Lecturer, LecturerId: id);
    }

    public async Task<Audience> BatchAsync(Caller caller, CancellationToken ct)
    {
        var batchId = await db.Users.Where(u => u.Id == caller.UserId).Select(u => u.BatchId).SingleOrDefaultAsync(ct);
        return batchId is null ? new Audience(TimetableView.None) : new Audience(TimetableView.Batch, BatchId: batchId);
    }

    /// <param name="anyDay">Any date in the wanted week; null for this week.</param>
    public async Task<MyTimetableDto> GetWeekAsync(Audience audience, DateOnly? anyDay, CancellationToken ct)
    {
        var monday = SriLankaTime.WeekStart(anyDay ?? Today);
        var sunday = monday.AddDays(6);

        var classes = await ClassesAsync(audience, monday, sunday, ct);
        var days = Enumerable.Range(0, 5)
            .Select(monday.AddDays)
            .Select(date => new MyDayDto(date, classes.Where(c => c.Date == date).ToList()))
            .ToList();

        return new MyTimetableDto(audience.View, monday, days, await MovedAwayAsync(audience, monday, sunday, ct));
    }

    public async Task<PersonalDashboardDto> GetDashboardAsync(Caller caller, Audience audience, CancellationToken ct)
    {
        var now = SriLankaTime.ToLocal(clock.GetUtcNow());
        var today = DateOnly.FromDateTime(now);
        var monday = SriLankaTime.WeekStart(today);

        var week = await ClassesAsync(audience, monday, monday.AddDays(6), ct);
        var movedAway = await MovedAwayAsync(audience, monday, monday.AddDays(6), ct);
        var next = (await ClassesAsync(audience, today, today.AddDays(NextClassLookaheadDays), ct))
            .FirstOrDefault(c => c.Status != OccurrenceStatus.Cancelled
                                 && (c.Date > today || c.StartTime > TimeOnly.FromDateTime(now)));
        var live = week.Where(c => c.Status != OccurrenceStatus.Cancelled).ToList();

        var requests = db.ClassRequests.Where(r => r.RequestedByUserId == caller.UserId);

        return new PersonalDashboardDto(
            today,
            week.Where(c => c.Date == today).ToList(),
            next,
            live.Count,
            live.Sum(c => (c.EndTime - c.StartTime).TotalHours),
            week.Where(c => c.Change != null).Concat(movedAway).OrderBy(c => c.Date).ThenBy(c => c.StartTime).ToList(),
            await requests.CountAsync(r => r.Status == ClassRequestStatus.Pending, ct),
            await requests.CountAsync(r => r.Status == ClassRequestStatus.NeedsNewTime, ct),
            await db.Notifications.CountAsync(n => n.UserId == caller.UserId && n.ReadAt == null, ct));
    }

    /// <summary>One day's published classes for the public display, by default today's.</summary>
    public async Task<PublicTimetableDto> GetPublicDayAsync(DateOnly? date, Guid? batchId, CancellationToken ct)
    {
        var day = date ?? Today;
        var query = Published().Where(o => o.Date == day);
        if (batchId is { } batch)
        {
            query = query.Where(o => o.BatchId == batch);
        }

        var rows = await query
            .OrderBy(o => o.StartsAt).ThenBy(o => o.Batch.Name).ThenBy(o => o.GroupNumber)
            .Select(o => new
            {
                o.StartsAt, o.EndsAt, o.Status, o.GroupNumber, o.IsOnline, BatchName = o.Batch.Name,
                SubjectCode = o.Session.Offering.Subject.Code, SubjectName = o.Session.Offering.Subject.Name,
                o.Session.SessionType, HallName = o.Hall.Name,
            })
            .ToListAsync(ct);

        return new PublicTimetableDto(
            day,
            clock.GetUtcNow(),
            rows.Select(r => new PublicClassDto(
                    TimeOnly.FromDateTime(SriLankaTime.ToLocal(r.StartsAt)),
                    TimeOnly.FromDateTime(SriLankaTime.ToLocal(r.EndsAt)),
                    r.SubjectCode, r.SubjectName, r.SessionType, r.BatchName, r.GroupNumber,
                    r.HallName, r.IsOnline, r.Status))
                .ToList());
    }

    /// <summary>Classes whose current date is in the range, in time order. Cancelled ones are included.</summary>
    public Task<List<MyClassDto>> ClassesAsync(Audience audience, DateOnly from, DateOnly to, CancellationToken ct) =>
        ToClassesAsync(Visible(audience).Where(o => o.Date >= from && o.Date <= to), from: null, to: null, ct);

    /// <summary>Classes that were in the range (and the audience) before a change, but no longer are.</summary>
    private async Task<List<MyClassDto>> MovedAwayAsync(Audience audience, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var earlier = db.SessionChanges.IgnoreQueryFilters()
            .Where(c => c.DeletedAt == null && c.PreviousDate >= from && c.PreviousDate <= to);
        if (audience.View == TimetableView.Halls)
        {
            earlier = earlier.Where(c => c.PreviousHall.Building.ManagerId == audience.HallManagerId);
        }

        var ids = await earlier.Select(c => c.OccurrenceId).Distinct().ToListAsync(ct);
        if (ids.Count == 0 || audience.View == TimetableView.None)
        {
            return [];
        }

        var stillHere = await Visible(audience)
            .Where(o => ids.Contains(o.Id) && o.Date >= from && o.Date <= to)
            .Select(o => o.Id)
            .ToListAsync(ct);
        var goneIds = ids.Except(stillHere).ToList();

        // A hall manager's moved class may now be in someone else's hall, so only the id matters there.
        var gone = audience.View == TimetableView.Halls ? Published() : Visible(audience);
        return await ToClassesAsync(gone.Where(o => goneIds.Contains(o.Id)), from, to, ct);
    }

    private IQueryable<OccurrenceRow> Published() =>
        TimetableQueries.LiveOccurrences(db)
            .Where(o => o.Session.Offering.Semester.Status != SemesterStatus.Draft);

    private IQueryable<OccurrenceRow> Visible(Audience audience)
    {
        var q = Published();
        return audience.View switch
        {
            TimetableView.Lecturer => q.Where(o => o.LecturerId == audience.LecturerId),
            TimetableView.Batch => q.Where(o => o.BatchId == audience.BatchId),
            TimetableView.Halls => q.Where(o => o.Hall.Building.ManagerId == audience.HallManagerId),
            _ => q.Where(o => false),
        };
    }

    /// <param name="from">
    /// With <paramref name="to"/>: the note shows where the class was while it was in this range.
    /// Without: where it was before its first change.
    /// </param>
    private async Task<List<MyClassDto>> ToClassesAsync(
        IQueryable<OccurrenceRow> query, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var rows = await query.OrderBy(o => o.StartsAt)
            .Select(o => new
            {
                o.Id, o.Date, o.StartsAt, o.EndsAt, o.Status, o.BatchId, BatchName = o.Batch.Name,
                o.GroupNumber, o.IsOnline,
                SubjectCode = o.Session.Offering.Subject.Code, SubjectName = o.Session.Offering.Subject.Name,
                o.Session.SessionType, o.Session.Source,
                LecturerName = o.Lecturer.Title + " " + o.Lecturer.FullName, HallName = o.Hall.Name,
            })
            .ToListAsync(ct);

        var ids = rows.Select(r => r.Id).ToList();
        var history = (await db.SessionChanges.IgnoreQueryFilters().AsNoTracking()
                .Where(c => c.DeletedAt == null && ids.Contains(c.OccurrenceId))
                .OrderBy(c => c.Id) // UUID v7: oldest first
                .Select(c => new
                {
                    c.OccurrenceId, c.Type, c.Reason, c.PreviousDate, c.PreviousStartTime, c.PreviousEndTime,
                    PreviousHallName = c.PreviousHall.Name, c.CreatedAt,
                })
                .ToListAsync(ct))
            .ToLookup(c => c.OccurrenceId);

        var recentAfter = clock.GetUtcNow() - RecentChange;

        return rows.Select(r =>
        {
            ClassChangeNoteDto? note = null;
            var changes = history[r.Id].ToList();
            if (changes.Count > 0)
            {
                var latest = changes[^1];
                var before = changes.FirstOrDefault(c => from is null || (c.PreviousDate >= from && c.PreviousDate <= to))
                             ?? changes[0];
                note = new ClassChangeNoteDto(
                    latest.Type, latest.Reason, before.PreviousDate, before.PreviousStartTime,
                    before.PreviousEndTime, before.PreviousHallName, latest.CreatedAt);
            }

            return new MyClassDto(
                r.Id,
                r.Date,
                TimeOnly.FromDateTime(SriLankaTime.ToLocal(r.StartsAt)),
                TimeOnly.FromDateTime(SriLankaTime.ToLocal(r.EndsAt)),
                r.SubjectCode,
                r.SubjectName,
                r.SessionType,
                r.Source,
                r.BatchId,
                r.BatchName,
                r.GroupNumber,
                r.LecturerName.Trim(),
                r.HallName,
                r.IsOnline,
                r.Status,
                note is not null && note.ChangedAt >= recentAfter,
                note);
        }).ToList();
    }
}
