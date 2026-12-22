using Microsoft.EntityFrameworkCore;
using Timetable.Api.Contracts.Me;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Exams;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Services.Timetable;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Services.Me;

/// <summary>The administrator's and the hall manager's dashboards (Member 5; screens 11 and 22).</summary>
public sealed class RoleDashboardService(ApplicationDbContext db, TimeProvider clock)
{
    public async Task<AdminDashboardDto> AdminAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var closedNow = await db.HallMaintenance.Where(m => m.StartsAt <= now && m.EndsAt > now)
            .Select(m => m.HallId).Distinct().CountAsync(ct);
        var halls = await db.Halls.CountAsync(ct);

        return new AdminDashboardDto(
            await db.Users.CountAsync(ct),
            await db.Subjects.CountAsync(ct),
            await db.Batches.CountAsync(ct),
            halls,
            await db.Roles.CountAsync(ct),
            await db.DegreeProgrammes.CountAsync(ct),
            await db.Lecturers.CountAsync(ct),
            await db.Semesters.Where(s => s.Status == SemesterStatus.Active)
                .Select(s => new ActiveSemesterDto(s.Id, s.AcademicYear + " Semester " + s.Number))
                .FirstOrDefaultAsync(ct),
            halls - closedNow,
            closedNow);
    }

    /// <param name="managerId">A hall manager sees their buildings' halls; null (an admin) sees every hall.</param>
    public async Task<HallDashboardDto> HallAsync(string? managerId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(SriLankaTime.ToLocal(now));

        var halls = db.Halls.AsNoTracking();
        if (managerId is not null)
        {
            halls = halls.Where(h => h.Building.ManagerId == managerId);
        }

        var rows = await halls.OrderBy(h => h.Building.Name).ThenBy(h => h.Name)
            .Select(h => new
            {
                h.Id, h.Name, h.BuildingId, BuildingName = h.Building.Name, h.Capacity, h.HallType,
            })
            .ToListAsync(ct);
        var hallIds = rows.Select(h => h.Id).ToList();

        var equipment = (await db.HallEquipment.AsNoTracking()
                .Where(e => hallIds.Contains(e.HallId) && e.Condition == EquipmentCondition.Working)
                .Select(e => new { e.HallId, e.Equipment.Name })
                .ToListAsync(ct))
            .ToLookup(e => e.HallId, e => e.Name);

        var closures = await db.HallMaintenance.AsNoTracking()
            .Where(m => hallIds.Contains(m.HallId) && m.EndsAt > now)
            .OrderBy(m => m.StartsAt)
            .Select(m => new { m.Id, m.HallId, HallName = m.Hall.Name, m.StartsAt, m.EndsAt, m.Reason })
            .ToListAsync(ct);
        var closedNow = closures.Where(m => m.StartsAt <= now).ToLookup(m => m.HallId);

        var statuses = rows.Select(h => new HallStatusDto(
                h.Id, h.Name, h.BuildingId, h.BuildingName, h.Capacity, h.HallType,
                equipment[h.Id].Order().ToList(),
                closedNow.Contains(h.Id) ? HallStatus.Maintenance : HallStatus.Available,
                closedNow.Contains(h.Id) ? closedNow[h.Id].Max(m => m.EndsAt) : null))
            .ToList();

        var published = TimetableQueries.LiveOccurrences(db)
            .Where(o => o.Session.Offering.Semester.Status != SemesterStatus.Draft
                        && o.Status != OccurrenceStatus.Cancelled);

        var displaced = new List<DisplacedSessionsDto>();
        foreach (var m in closures)
        {
            var affected = await published.CountAsync(
                o => o.HallId == m.HallId && o.StartsAt > now && o.StartsAt < m.EndsAt && o.EndsAt > m.StartsAt, ct);
            if (affected > 0)
            {
                displaced.Add(new DisplacedSessionsDto(m.Id, m.HallId, m.HallName, m.StartsAt, m.EndsAt, m.Reason, affected));
            }
        }

        // CA exams (Member 2) that use one of these halls. Each exam lists only the rooms the
        // manager looks after, so a manager never sees seating in another building.
        var examRows = await db.ExamBookings.AsNoTracking()
            .Where(e => e.Status == ExamBookingStatus.Scheduled && e.EndsAt > now
                        && e.Rooms.Any(r => hallIds.Contains(r.HallId)))
            .OrderBy(e => e.StartsAt)
            .Take(UpcomingExamLimit)
            .Select(e => new
            {
                e.Id,
                SubjectCode = e.Offering.Subject.Code,
                SubjectName = e.Offering.Subject.Name,
                BatchName = e.Offering.Batch.Name,
                e.StartsAt,
                e.EndsAt,
                Rooms = e.Rooms
                    .Where(r => hallIds.Contains(r.HallId))
                    .OrderBy(r => r.Hall.Name)
                    .Select(r => new { r.HallId, HallName = r.Hall.Name, r.FirstIndex, r.LastIndex, r.StudentCount })
                    .ToList(),
            })
            .ToListAsync(ct);

        var exams = examRows
            .Select(e => new HallExamDto(
                e.Id, e.SubjectCode, e.SubjectName, e.BatchName, e.StartsAt, e.EndsAt,
                e.Rooms.Select(r => new HallExamRoomDto(r.HallId, r.HallName, r.FirstIndex, r.LastIndex, r.StudentCount))
                    .ToList()))
            .ToList();

        var underMaintenance = statuses.Count(s => s.Status == HallStatus.Maintenance);
        return new HallDashboardDto(
            statuses.Count,
            statuses.Count - underMaintenance,
            underMaintenance,
            await published.CountAsync(o => hallIds.Contains(o.HallId) && o.Date == today, ct),
            statuses,
            displaced,
            exams);
    }

    /// <summary>The dashboard lists this many exams; the Hall Timetable shows the rest.</summary>
    private const int UpcomingExamLimit = 10;
}
