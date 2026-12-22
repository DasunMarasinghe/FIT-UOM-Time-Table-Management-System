using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Halls;
using Timetable.Api.Data;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Services.Academic;

namespace Timetable.Api.Services.Halls;

/// <summary>
/// Which lecturers teach each offering, and for how many hours a week. The same lecturer twice
/// on one offering returns 409 DUPLICATE (unique index).
/// Timetable sessions need an allocated lecturer (TimetableGuards.EnsureAllocatedAsync), so an
/// allocation that sessions still use cannot be deleted or moved to another lecturer or
/// offering: 409 IN_USE. Changing only its weekly hours or role is allowed.
/// </summary>
public class AllocationService(ApplicationDbContext db) : ICrudService<AllocationDto, AllocationRequest, AllocationQuery>
{
    private static readonly Expression<Func<Allocation, AllocationDto>> ToDto =
        a => new AllocationDto(
            a.Id, a.OfferingId, a.Offering.SemesterId, a.Offering.Subject.Code, a.Offering.Subject.Name,
            a.Offering.Batch.Name, a.LecturerId, (a.Lecturer.Title + " " + a.Lecturer.FullName).Trim(),
            a.WeeklyHours, a.Role, a.CreatedAt, a.UpdatedAt);

    public Task<PagedResult<AllocationDto>> ListAsync(AllocationQuery query, CancellationToken ct)
    {
        var q = db.Allocations.AsNoTracking();
        if (query.OfferingId is { } offeringId) q = q.Where(a => a.OfferingId == offeringId);
        if (query.LecturerId is { } lecturerId) q = q.Where(a => a.LecturerId == lecturerId);
        if (query.SemesterId is { } semesterId) q = q.Where(a => a.Offering.SemesterId == semesterId);
        if (query.SearchPattern is { } s)
            q = q.Where(a => EF.Functions.ILike(a.Offering.Subject.Code, s) ||
                             EF.Functions.ILike(a.Offering.Subject.Name, s) ||
                             EF.Functions.ILike(a.Lecturer.FullName, s));

        return q.OrderBy(a => a.Offering.Subject.Code).ThenBy(a => a.Offering.Batch.Name).ThenBy(a => a.Role)
            .Select(ToDto).ToPagedAsync(query, ct);
    }

    public async Task<AllocationDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.Allocations.AsNoTracking().Where(a => a.Id == id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Allocation", id);

    public async Task<AllocationDto> CreateAsync(AllocationRequest request, CancellationToken ct)
    {
        var entity = new Allocation();
        Apply(entity, request);
        db.Allocations.Add(entity);
        await db.SaveChangesAsync(ct);
        return await GetAsync(entity.Id, ct);
    }

    public async Task<AllocationDto> UpdateAsync(Guid id, AllocationRequest request, CancellationToken ct)
    {
        var entity = await db.Allocations.FindAsync([id], ct) ?? throw new NotFoundException("Allocation", id);
        if (entity.OfferingId != request.OfferingId || entity.LecturerId != request.LecturerId)
        {
            await EnsureNotUsedBySessionsAsync(entity, ct);
        }

        Apply(entity, request);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Allocations.FindAsync([id], ct) ?? throw new NotFoundException("Allocation", id);
        await EnsureNotUsedBySessionsAsync(entity, ct);
        db.Allocations.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// 409 IN_USE while sessions of the allocation's offering are taught by its lecturer, e.g.
    /// "Dr. Nadeesha Perera's allocation to IN2101 for IT 2024 has 2 timetable sessions."
    /// Reads the saved offering and lecturer, so call it before applying any change.
    /// </summary>
    private async Task EnsureNotUsedBySessionsAsync(Allocation entity, CancellationToken ct)
    {
        var sessions = await db.Sessions.CountAsync(
            s => s.OfferingId == entity.OfferingId && s.LecturerId == entity.LecturerId, ct);
        if (sessions == 0) return;

        var label = await db.Allocations.AsNoTracking()
            .Where(a => a.Id == entity.Id)
            .Select(a => (a.Lecturer.Title + " " + a.Lecturer.FullName).Trim() + "'s allocation to "
                         + a.Offering.Subject.Code + " for " + a.Offering.Batch.Name)
            .FirstAsync(ct);

        DeleteGuard.ThrowIfInUse(label, (sessions, "timetable session", "timetable sessions"));
    }

    private static void Apply(Allocation entity, AllocationRequest request)
    {
        entity.OfferingId = request.OfferingId;
        entity.LecturerId = request.LecturerId;
        entity.WeeklyHours = request.WeeklyHours;
        entity.Role = request.Role;
    }
}
