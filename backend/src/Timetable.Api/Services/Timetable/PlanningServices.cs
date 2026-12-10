using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Timetable;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Halls;
using Timetable.Application.Timetable.FreeSlots;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Services.Timetable;

/// <summary>Turns a free slot request for an offering into a search by the finder.</summary>
public sealed class FreeSlotService(ApplicationDbContext db, SlotsWithHallsFinder finder)
{
    public async Task<IReadOnlyList<FreeSlotDto>> FindAsync(FreeSlotQuery query, CancellationToken ct)
    {
        var offering = await db.Offerings.AsNoTracking()
                           .Where(o => o.Id == query.OfferingId)
                           .Select(o => new { o.SemesterId, o.BatchId, o.Semester.Status, o.ExpectedStudents })
                           .FirstOrDefaultAsync(ct)
                       ?? throw new NotFoundException("Offering", query.OfferingId);

        if (offering.Status == SemesterStatus.Closed)
        {
            throw new TimetableException(StatusCodes.Status409Conflict, "SEMESTER_CLOSED",
                "Semester is closed", "The timetable of a CLOSED semester cannot change.");
        }

        await TimetableGuards.EnsureAllocatedAsync(db, query.OfferingId, query.LecturerId, ct);

        var slots = await finder.FindAsync(new FreeSlotRequest
        {
            SemesterId = offering.SemesterId,
            BatchId = offering.BatchId,
            LecturerId = query.LecturerId,
            GroupNumber = query.GroupNumber,
            HallId = query.HallId,
            Duration = TimeSpan.FromMinutes(query.Minutes),
            SessionType = query.SessionType,
            Recurrence = query.Recurrence,
            IsOnline = query.IsOnline,
            From = query.From,
            To = query.To,
            Limit = query.Limit,
            EarliestStart = query.EarliestStart,
            LatestEnd = query.LatestEnd,
            RequiredEquipmentIds = query.Equipment.Distinct().ToList()
        }, offering.ExpectedStudents, ct);

        // Capacity and working equipment of the suggested halls, for the results table.
        var hallIds = slots.Select(s => s.HallId).Distinct().ToList();
        var capacity = await db.Halls.AsNoTracking()
            .Where(h => hallIds.Contains(h.Id))
            .ToDictionaryAsync(h => h.Id, h => h.Capacity, ct);
        var equipment = (await db.HallEquipment.AsNoTracking()
                .Where(e => hallIds.Contains(e.HallId) && e.Condition == EquipmentCondition.Working)
                .Select(e => new { e.HallId, e.Equipment.Name })
                .ToListAsync(ct))
            .ToLookup(e => e.HallId, e => e.Name);

        return slots
            .Select(s => new FreeSlotDto(
                s.Slot.Day, s.Slot.Start, s.Slot.End, s.Slot.FirstDate, s.Slot.DateCount, s.Slot.Score,
                s.Slot.Reasons, s.HallId, s.HallName, s.SpareSeats,
                capacity.GetValueOrDefault(s.HallId),
                equipment[s.HallId].Distinct().Order().ToList()))
            .ToList();
    }
}

/// <summary>
/// Lists offerings whose weekly hours are not fully in the timetable yet. Planned hours for
/// one student = whole-batch sessions + the busiest lab or tutorial group. Weekly sessions
/// count in full, odd or even weeks count half, and one-off, extra and makeup classes are ignored.
/// </summary>
public sealed class UnallocatedService(ApplicationDbContext db)
{
    public async Task<PagedResult<UnallocatedOfferingDto>> ListAsync(UnallocatedQuery query, CancellationToken ct)
    {
        var items = await ListAllAsync(query, ct);

        return new PagedResult<UnallocatedOfferingDto>(
            items.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList(),
            query.Page, query.PageSize, items.Count);
    }

    /// <summary>Every unallocated offering that matches, without paging.</summary>
    public async Task<IReadOnlyList<UnallocatedOfferingDto>> ListAllAsync(UnallocatedQuery query, CancellationToken ct)
    {
        var offerings = db.Offerings.AsNoTracking().AsQueryable();
        if (query.SemesterId is { } semesterId) offerings = offerings.Where(o => o.SemesterId == semesterId);
        if (query.BatchId is { } batchId) offerings = offerings.Where(o => o.BatchId == batchId);
        if (query.SearchPattern is { } p)
            offerings = offerings.Where(o => EF.Functions.ILike(o.Subject.Code, p) ||
                                             EF.Functions.ILike(o.Subject.Name, p) ||
                                             EF.Functions.ILike(o.Batch.Name, p));

        var rows = await offerings
            .OrderBy(o => o.Subject.Code).ThenBy(o => o.Batch.Name)
            .Select(o => new
            {
                o.Id, o.SemesterId, SubjectCode = o.Subject.Code, SubjectName = o.Subject.Name,
                o.BatchId, BatchName = o.Batch.Name, Required = o.Subject.WeeklyHours
            })
            .ToListAsync(ct);

        var sessions = await db.Sessions.AsNoTracking()
            .Where(s => offerings.Select(o => o.Id).Contains(s.OfferingId) &&
                        s.Source == SessionSource.Timetable &&
                        s.Recurrence != Recurrence.Once)
            .Select(s => new { s.OfferingId, s.GroupNumber, s.StartTime, s.EndTime, s.Recurrence })
            .ToListAsync(ct);

        var byOffering = sessions.ToLookup(s => s.OfferingId);

        var items = rows
            .Select(o =>
            {
                var mine = byOffering[o.Id].ToList();
                decimal Hours(IEnumerable<(TimeOnly Start, TimeOnly End, Recurrence Recurrence)> list) =>
                    list.Sum(s => (decimal)(s.End - s.Start).TotalHours *
                                  (s.Recurrence == Recurrence.Weekly ? 1m : 0.5m));

                var whole = Hours(mine.Where(s => s.GroupNumber is null)
                    .Select(s => (s.StartTime, s.EndTime, s.Recurrence)));
                var busiestGroup = mine.Where(s => s.GroupNumber is not null)
                    .GroupBy(s => s.GroupNumber)
                    .Select(g => Hours(g.Select(s => (s.StartTime, s.EndTime, s.Recurrence))))
                    .DefaultIfEmpty(0m)
                    .Max();

                var planned = whole + busiestGroup;

                return new UnallocatedOfferingDto(
                    o.Id, o.SemesterId, o.SubjectCode, o.SubjectName, o.BatchId, o.BatchName,
                    o.Required, planned, o.Required - planned,
                    planned == 0 ? ScheduleStatus.NotScheduled : ScheduleStatus.PartlyScheduled);
            })
            .Where(o => o.MissingHours > 0)
            .ToList();

        return items;
    }
}
