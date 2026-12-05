using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Data;
using Timetable.Application.Academic;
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

internal static class TimetableQueries
{
    /// <summary>
    /// Occurrences that are not deleted, still visible when their session was deleted
    /// (past classes are kept as history).
    /// </summary>
    public static IQueryable<Domain.Timetable.Occurrence> LiveOccurrences(ApplicationDbContext db) =>
        db.Occurrences.IgnoreQueryFilters().AsNoTracking().Where(o => o.DeletedAt == null);
}
