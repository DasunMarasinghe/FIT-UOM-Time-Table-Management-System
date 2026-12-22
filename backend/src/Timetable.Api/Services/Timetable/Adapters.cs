using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Data;
using Timetable.Application.Academic;
using Timetable.Application.Timetable;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Services.Timetable;

// Database implementations of the interfaces the timetable logic (src/Timetable.Application) needs.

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
                o.IsOnline,
                o.ExamBookingId))
            .ToListAsync(cancellationToken);
    }
}

// IAcademicCalendar is implemented by Member 2's engine: Services/Academic/AcademicCalendar.cs.

internal static class TimetableQueries
{
    /// <summary>
    /// Occurrences that are not deleted, still visible when their session was deleted
    /// (past classes are kept as history).
    /// </summary>
    public static IQueryable<Domain.Timetable.Occurrence> LiveOccurrences(ApplicationDbContext db) =>
        db.Occurrences.IgnoreQueryFilters().AsNoTracking().Where(o => o.DeletedAt == null);

    /// <summary>
    /// The rooms of one CA exam are one sitting for its lecturer and batch: keeps one row per
    /// exam (and every ordinary class), so hours and counts do not multiply by the rooms.
    /// </summary>
    public static IEnumerable<T> OneRowPerExam<T>(IEnumerable<T> rows, Func<T, Guid> id, Func<T, Guid?> examBookingId) =>
        rows.DistinctBy(r => examBookingId(r) ?? id(r));
}
