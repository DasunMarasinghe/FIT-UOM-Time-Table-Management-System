using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Halls;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Services.Timetable;
using Timetable.Application.Academic;
using Timetable.Application.Halls.Workload;

namespace Timetable.Api.Services.Halls;

/// <summary>Loads what <see cref="WorkloadEngine"/> needs for one semester.</summary>
public sealed class WorkloadService(ApplicationDbContext db)
{
    public async Task<PagedResult<LecturerWorkloadDto>> ListAsync(WorkloadQuery query, CancellationToken ct)
    {
        var workloads = await CalculateAsync(query.SemesterId, query.DepartmentId, query.SearchPattern, ct);

        var matching = workloads
            .Where(w => query.Status is null || w.Status == query.Status)
            .OrderByDescending(w => w.Status)
            .ThenByDescending(w => w.LoadPercent)
            .ThenBy(w => w.Lecturer.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new PagedResult<LecturerWorkloadDto>(
            matching.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).Select(ToDto).ToList(),
            query.Page, query.PageSize, matching.Count);
    }

    public async Task<IReadOnlyList<DepartmentBalanceDto>> BalanceAsync(BalanceQuery query, CancellationToken ct)
    {
        var workloads = await CalculateAsync(query.SemesterId, query.DepartmentId, search: null, ct);

        return WorkloadEngine.Balance(workloads)
            .Select(d => new DepartmentBalanceDto(
                d.DepartmentId, d.DepartmentCode, d.DepartmentName, d.GapPercent,
                d.Lecturers.Count(l => l.CanTakeMore),
                d.Lecturers.Select(ToDto).ToList()))
            .ToList();
    }

    private async Task<IReadOnlyList<LecturerWorkload>> CalculateAsync(
        Guid? semesterId, Guid? departmentId, string? search, CancellationToken ct)
    {
        var semesters = db.Semesters.AsNoTracking();
        semesters = semesterId is { } wanted
            ? semesters.Where(s => s.Id == wanted)
            : semesters.Where(s => s.Status == SemesterStatus.Active);

        var semester = await semesters.Select(s => new { s.Id, s.StartDate, s.EndDate }).FirstOrDefaultAsync(ct)
                       ?? throw (semesterId is { } missing
                           ? new NotFoundException("Semester", missing)
                           : (ApiException)new SemesterRequiredException());

        var lecturers = db.Lecturers.AsNoTracking();
        if (departmentId is { } department) lecturers = lecturers.Where(l => l.DepartmentId == department);
        if (search is not null) lecturers = lecturers.Where(l => EF.Functions.ILike(l.FullName, search));

        var rows = await lecturers
            .Select(l => new
            {
                l.Id, l.Title, l.FullName, l.DepartmentId,
                DepartmentCode = l.Department.Code, DepartmentName = l.Department.Name, l.MaxWeeklyHours
            })
            .ToListAsync(ct);

        var planned = await db.Allocations.AsNoTracking()
            .Where(a => a.Offering.SemesterId == semester.Id)
            .GroupBy(a => a.LecturerId)
            .Select(g => new { LecturerId = g.Key, Hours = g.Sum(a => a.WeeklyHours) })
            .ToDictionaryAsync(x => x.LecturerId, x => x.Hours, ct);

        // Every class of the semester, so the engine can tell when the timetable begins.
        var classes = await TimetableQueries.LiveOccurrences(db)
            .Where(o => o.Session.Offering.SemesterId == semester.Id)
            .Select(o => new { o.LecturerId, o.Date, o.StartsAt, o.EndsAt, o.Status })
            .ToListAsync(ct);

        var periods = await db.AcademicCalendarEvents.AsNoTracking()
            .Where(e => e.SemesterId == semester.Id)
            .Select(e => new NonTeachingPeriod(e.StartsOn, e.EndsOn))
            .ToListAsync(ct);

        // TEMPORARY like EfAcademicCalendar: use Member 2's calendar engine when it exists.
        var weeks = TeachingCalendar.GetTeachingWeeks(semester.StartDate, semester.EndDate, periods)
            .Select(w => w.Monday)
            .ToList();

        return WorkloadEngine.Calculate(
            rows.Select(l => new WorkloadLecturer(
                l.Id, (l.Title + " " + l.FullName).Trim(), l.DepartmentId, l.DepartmentCode, l.DepartmentName,
                l.MaxWeeklyHours, planned.GetValueOrDefault(l.Id))),
            classes.Select(c => new TaughtClass(c.LecturerId, c.Date, c.EndsAt - c.StartsAt, c.Status)).ToList(),
            weeks);
    }

    private static LecturerWorkloadDto ToDto(LecturerWorkload w) => new(
        w.Lecturer.LecturerId, w.Lecturer.Name, w.Lecturer.DepartmentCode, w.Lecturer.MaxWeeklyHours,
        w.Lecturer.PlannedWeeklyHours, w.AverageWeekHours, w.BusiestWeekHours, w.BusiestWeek,
        w.LoadPercent, w.Status, w.CanTakeMore,
        w.Weeks.Select(x => new WorkloadWeekDto(x.WeekStart, x.Hours)).ToList());
}
