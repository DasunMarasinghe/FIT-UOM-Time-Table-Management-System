using Microsoft.EntityFrameworkCore;
using Timetable.Api.Contracts.Timetable;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;
using Timetable.Application.Timetable.Problems;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Services.Timetable;

/// <summary>The coordinator's numbers for one semester (Member 3).</summary>
public sealed class DashboardService(
    ApplicationDbContext db,
    UnallocatedService unallocated,
    ProblemService problems,
    TimeProvider clock)
{
    /// <param name="semesterId">Null for the ACTIVE semester.</param>
    public async Task<CoordinatorDashboardDto> GetCoordinatorAsync(Guid? semesterId, CancellationToken ct)
    {
        var semester = await db.Semesters.AsNoTracking()
            .Where(s => semesterId == null ? s.Status == SemesterStatus.Active : s.Id == semesterId)
            .Select(s => new { s.Id, s.AcademicYear, s.Number, s.Status })
            .FirstOrDefaultAsync(ct);

        if (semester is null)
        {
            throw semesterId is null
                ? new TimetableException(StatusCodes.Status404NotFound, "NO_ACTIVE_SEMESTER",
                    "No active semester", "No semester is ACTIVE. Ask for one with ?semesterId=.")
                : new TimetableException(StatusCodes.Status404NotFound, "NOT_FOUND",
                    "Semester not found", $"Semester {semesterId} does not exist.");
        }

        var today = DateOnly.FromDateTime(SriLankaTime.ToLocal(clock.GetUtcNow()));
        var weekStart = SriLankaTime.WeekStart(today);
        var weekEnd = weekStart.AddDays(7);

        var sessions = await db.Sessions.CountAsync(s => s.Offering.SemesterId == semester.Id, ct);

        var week = await TimetableQueries.LiveOccurrences(db)
            .Where(o => o.Session.Offering.SemesterId == semester.Id &&
                        o.Date >= weekStart && o.Date < weekEnd)
            .Select(o => new { o.Date, o.Status })
            .ToListAsync(ct);

        var missing = await unallocated.ListAllAsync(new UnallocatedQuery { SemesterId = semester.Id }, ct);
        var found = await problems.ListAsync(new ProblemQuery { SemesterId = semester.Id }, ct);

        return new CoordinatorDashboardDto(
            semester.Id,
            semester.AcademicYear,
            semester.Number,
            semester.Status,
            sessions,
            weekStart,
            week.Count(o => o.Status != OccurrenceStatus.Cancelled),
            week.Count(o => o.Date == today && o.Status != OccurrenceStatus.Cancelled),
            week.Count(o => o.Status == OccurrenceStatus.Cancelled),
            week.Count(o => o.Status == OccurrenceStatus.Moved),
            missing.Count(o => o.Status == ScheduleStatus.NotScheduled),
            missing.Count(o => o.Status == ScheduleStatus.PartlyScheduled),
            found.Count(p => p.Severity == ProblemSeverity.Blocking),
            found.Count(p => p.Severity == ProblemSeverity.Warning));
    }
}
