using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Data;
using Timetable.Application.Academic;
using Timetable.Application.Halls;
using Timetable.Application.Timetable;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Services.Timetable;

// Database implementations of the interfaces the timetable logic (src/Timetable.Application) needs.
// The TEMPORARY ones are placeholders until the owning member builds the real version.

/// <summary>Loads saved classes for the clash checker in one query.</summary>
public sealed class EfOccurrenceReader(ApplicationDbContext db) : IOccurrenceReader
{
    public async Task<IReadOnlyList<ScheduledClass>> GetScheduledAsync(
        ScheduledClassQuery query,
        CancellationToken cancellationToken = default)
    {
        var from = query.From.ToUniversalTime();
        var to = query.To.ToUniversalTime();
        var hallIds = query.HallIds.ToList();
        var lecturerIds = query.LecturerIds.ToList();
        var batchIds = query.BatchIds.ToList();
        var excluded = query.ExcludedOccurrenceIds.ToList();

        return await TimetableQueries.LiveOccurrences(db)
            .Where(o => o.Status != OccurrenceStatus.Cancelled && !excluded.Contains(o.Id))
            .Where(o => o.StartsAt < to && o.EndsAt > from)
            .Where(o => hallIds.Contains(o.HallId) ||
                        lecturerIds.Contains(o.LecturerId) ||
                        batchIds.Contains(o.BatchId))
            .Select(o => new ScheduledClass(
                o.Id,
                o.Session.Offering.Subject.Code,
                o.HallId,
                o.LecturerId,
                o.BatchId,
                o.StartsAt,
                o.EndsAt,
                o.Status,
                o.GroupNumber,
                o.IsOnline))
            .ToListAsync(cancellationToken);
    }
}

/// <summary>
/// TEMPORARY until Member 2's calendar engine. Uses the semester's dates and treats every
/// calendar event (holiday, exam week, study week, and any type added later) as days off.
/// </summary>
public sealed class EfAcademicCalendar(ApplicationDbContext db) : IAcademicCalendar
{
    public async Task<IReadOnlyList<DateOnly>> GetClassDatesAsync(
        Guid semesterId,
        DayOfWeek day,
        Recurrence recurrence,
        DateOnly? onceDate = null,
        CancellationToken cancellationToken = default)
    {
        var semester = await db.Semesters.AsNoTracking()
                           .Where(s => s.Id == semesterId)
                           .Select(s => new { s.StartDate, s.EndDate })
                           .FirstOrDefaultAsync(cancellationToken)
                       ?? throw new NotFoundException("Semester", semesterId);

        var periods = await db.AcademicCalendarEvents.AsNoTracking()
            .Where(e => e.SemesterId == semesterId)
            .Select(e => new NonTeachingPeriod(e.StartsOn, e.EndsOn))
            .ToListAsync(cancellationToken);

        return TeachingCalendar.GetClassDates(
            semester.StartDate, semester.EndDate, periods, day, recurrence, onceDate);
    }
}

/// <summary>
/// TEMPORARY until Member 4's halls exist: every hall is open, has no size limit and is
/// named from its id. Lecturer names are real; lecturer availability is not known yet.
/// </summary>
public sealed class PlaceholderResourceFacts(ApplicationDbContext db) : IResourceFacts
{
    public async Task<ResourceFacts> GetAsync(
        IReadOnlySet<Guid> hallIds,
        IReadOnlySet<Guid> lecturerIds,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default)
    {
        var ids = lecturerIds.ToList();
        var names = await db.Lecturers.AsNoTracking()
            .Where(l => ids.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, l => (l.Title + " " + l.FullName).Trim(), cancellationToken);

        var halls = hallIds.ToDictionary(
            id => id,
            id => new HallFacts(PlaceholderHallName(id), int.MaxValue, new HashSet<Guid>(), [], []));

        var lecturers = lecturerIds.ToDictionary(
            id => id,
            id => new LecturerFacts(names.GetValueOrDefault(id, "The lecturer"), []));

        return new ResourceFacts(halls, lecturers);
    }

    public static string PlaceholderHallName(Guid hallId) => $"Hall {hallId.ToString()[..8]}";
}

/// <summary>
/// TEMPORARY until Member 4's workload engine: a lecturer's booked hours in a week are the
/// lengths of their classes that week, and the limit is lecturers.max_weekly_hours.
/// </summary>
public sealed class EfWorkloadReader(ApplicationDbContext db) : IWorkloadReader
{
    public async Task<IReadOnlyList<LecturerWeekLoad>> GetWeeklyLoadsAsync(
        IReadOnlySet<Guid> lecturerIds,
        IReadOnlySet<DateOnly> weekStarts,
        IReadOnlySet<Guid> excludedOccurrenceIds,
        CancellationToken cancellationToken = default)
    {
        if (lecturerIds.Count == 0 || weekStarts.Count == 0)
        {
            return [];
        }

        var ids = lecturerIds.ToList();
        var excluded = excludedOccurrenceIds.ToList();
        var first = weekStarts.Min();
        var last = weekStarts.Max().AddDays(7);

        var maximums = await db.Lecturers.AsNoTracking()
            .Where(l => ids.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, l => l.MaxWeeklyHours, cancellationToken);

        var classes = await TimetableQueries.LiveOccurrences(db)
            .Where(o => ids.Contains(o.LecturerId) &&
                        o.Status != OccurrenceStatus.Cancelled &&
                        !excluded.Contains(o.Id) &&
                        o.Date >= first && o.Date < last)
            .Select(o => new { o.LecturerId, o.Date, o.StartsAt, o.EndsAt })
            .ToListAsync(cancellationToken);

        var booked = classes
            .GroupBy(c => (c.LecturerId, Week: SriLankaTime.WeekStart(c.Date)))
            .ToDictionary(g => g.Key, g => TimeSpan.FromTicks(g.Sum(c => (c.EndsAt - c.StartsAt).Ticks)));

        return (from lecturer in lecturerIds
                from week in weekStarts
                select new LecturerWeekLoad(
                    lecturer,
                    week,
                    booked.GetValueOrDefault((lecturer, week)),
                    TimeSpan.FromHours(maximums.GetValueOrDefault(lecturer, int.MaxValue / 3600))))
            .ToList();
    }
}

internal static class TimetableQueries
{
    /// <summary>
    /// Occurrences that are not deleted, still visible when their session was deleted
    /// (past classes are kept as history).
    /// </summary>
    public static IQueryable<Domain.Timetable.Occurrence> LiveOccurrences(ApplicationDbContext db) =>
        db.Occurrences.IgnoreQueryFilters().AsNoTracking().Where(o => o.DeletedAt == null);
}
