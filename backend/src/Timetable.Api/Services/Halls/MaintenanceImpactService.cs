using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Contracts.Halls;
using Timetable.Api.Data;
using Timetable.Api.Services.Timetable;
using Timetable.Application.Halls.Relocation;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Services.Halls;

/// <summary>
/// What a hall closure affects, and where those classes could go. Nothing here changes the
/// timetable: POST /maintenance/{id}/relocate-classes (Member 5) applies the moves, so that each change is
/// recorded and the people affected are told.
/// </summary>
public sealed class MaintenanceImpactService(
    ApplicationDbContext db,
    RelocationPlanner planner,
    TimeProvider clock)
{
    /// <summary>Classes in the hall during the period that are not cancelled and have not started.</summary>
    public async Task<IReadOnlyList<AffectedClassDto>> AffectedAsync(
        Guid hallId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        (await LoadAsync(hallId, from, to, ct)).Select(a => a.Dto).ToList();

    public async Task<RelocationPlanDto> PlanAsync(Guid maintenanceId, CancellationToken ct)
    {
        var closure = await db.HallMaintenance.AsNoTracking()
                          .Where(m => m.Id == maintenanceId)
                          .Select(m => new { m.HallId, HallName = m.Hall.Name, m.StartsAt, m.EndsAt, m.Reason })
                          .FirstOrDefaultAsync(ct)
                      ?? throw new NotFoundException("Maintenance", maintenanceId);

        var affected = await LoadAsync(closure.HallId, closure.StartsAt, closure.EndsAt, ct);
        var details = affected.ToDictionary(a => a.Move.OccurrenceId, a => a.Dto);

        var moves = (await planner.PlanAsync(closure.HallId, affected.Select(a => a.Move).ToList(), ct))
            .Select(r => new RelocationDto(
                details[r.Class.OccurrenceId],
                r.NewHall is null ? null : HallSuggestionService.ToDto(r.NewHall),
                r.Alternatives
                    .Select(a => new AlternativeTimeDto(
                        a.Date, a.Start, a.End, HallSuggestionService.ToDto(a.Hall), a.Reasons))
                    .ToList(),
                r.NewHall is not null ? null
                    : r.Alternatives.Count > 0 ? "No hall is free at this time. Other times are suggested."
                    : "No hall is free at this time, and no other time was found in the next two weeks."))
            .ToList();

        var placed = moves.Count(m => m.NewHall is not null);

        return new RelocationPlanDto(
            maintenanceId, closure.HallId, closure.HallName, closure.StartsAt, closure.EndsAt, closure.Reason,
            moves.Count, placed, moves.Count - placed, moves);
    }

    private async Task<List<(ClassToMove Move, AffectedClassDto Dto)>> LoadAsync(
        Guid hallId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var fromUtc = from.ToUniversalTime();
        var toUtc = to.ToUniversalTime();

        var capacity = await db.Halls.Where(h => h.Id == hallId).Select(h => h.Capacity).FirstOrDefaultAsync(ct);

        var rows = await TimetableQueries.LiveOccurrences(db)
            .Where(o => o.HallId == hallId && o.Status != OccurrenceStatus.Cancelled &&
                        o.StartsAt < toUtc && o.EndsAt > fromUtc && o.StartsAt > now)
            .OrderBy(o => o.StartsAt)
            .Select(o => new
            {
                o.Id, o.Date, o.StartsAt, o.EndsAt, o.BatchId, BatchName = o.Batch.Name, o.GroupNumber,
                o.LecturerId, LecturerName = (o.Lecturer.Title + " " + o.Lecturer.FullName).Trim(), o.IsOnline,
                o.Session.SessionType, o.Session.Offering.SemesterId,
                SubjectCode = o.Session.Offering.Subject.Code, o.Session.Offering.ExpectedStudents
            })
            .ToListAsync(ct);

        return rows.Select(o =>
        {
            // The size of a lab or tutorial group is not recorded, so a group needs no more seats
            // than the hall it is leaving. A whole batch needs a seat each.
            var seats = o.GroupNumber is null ? o.ExpectedStudents : Math.Min(o.ExpectedStudents, capacity);

            return (
                new ClassToMove(
                    o.Id, o.SemesterId, o.BatchId, o.LecturerId, o.GroupNumber, o.IsOnline, o.SessionType,
                    new TimeRange(o.StartsAt, o.EndsAt), seats),
                new AffectedClassDto(
                    o.Id, o.Date,
                    TimeOnly.FromDateTime(SriLankaTime.ToLocal(o.StartsAt)),
                    TimeOnly.FromDateTime(SriLankaTime.ToLocal(o.EndsAt)),
                    o.SubjectCode, o.BatchId, o.BatchName, o.GroupNumber, o.LecturerId, o.LecturerName,
                    o.SessionType, o.IsOnline, seats));
        }).ToList();
    }
}
