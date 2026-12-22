using Microsoft.EntityFrameworkCore;
using Timetable.Api.Data;
using Timetable.Api.Services.Timetable;
using Timetable.Application.Halls;
using Timetable.Application.Halls.Workload;

namespace Timetable.Api.Services.Halls;

/// <summary>Gives the clash checker each lecturer's booked hours in a week, and their limit.</summary>
public sealed class HallWorkloadReader(ApplicationDbContext db) : IWorkloadReader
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
        var end = weekStarts.Max().AddDays(7);

        var maximums = await db.Lecturers.AsNoTracking()
            .Where(l => ids.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, l => l.MaxWeeklyHours, cancellationToken);

        var classes = await TimetableQueries.LiveOccurrences(db)
            .Where(o => ids.Contains(o.LecturerId) && !excluded.Contains(o.Id) &&
                        o.Date >= first && o.Date < end)
            .Select(o => new { o.Id, o.LecturerId, o.Date, o.StartsAt, o.EndsAt, o.Status, o.ExamBookingId })
            .ToListAsync(cancellationToken);

        var booked = WorkloadEngine.BookedByWeek(
            TimetableQueries.OneRowPerExam(classes, c => c.Id, c => c.ExamBookingId)
                .Select(c => new TaughtClass(c.LecturerId, c.Date, c.EndsAt - c.StartsAt, c.Status)));

        return (from lecturer in lecturerIds
                from week in weekStarts
                select new LecturerWeekLoad(
                    lecturer,
                    week,
                    booked.GetValueOrDefault((lecturer, week)),
                    // A lecturer with no record has no limit.
                    maximums.TryGetValue(lecturer, out var hours) ? TimeSpan.FromHours(hours) : TimeSpan.MaxValue))
            .ToList();
    }
}
