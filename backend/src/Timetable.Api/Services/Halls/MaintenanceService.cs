using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Halls;
using Timetable.Api.Data;
using Timetable.Api.Domain.Halls;

namespace Timetable.Api.Services.Halls;

/// <summary>
/// Periods when a hall cannot be used. One record comes back with the classes it affects; see
/// <see cref="MaintenanceImpactService"/> for where they could go.
/// </summary>
// TODO(Member 1): a hall manager may only record maintenance for halls in their own building (CanManageHall).
public class MaintenanceService(ApplicationDbContext db, MaintenanceImpactService impact)
{
    private IQueryable<MaintenanceDto> Query(IQueryable<HallMaintenance> rows) =>
        rows.Select(m => new MaintenanceDto(
            m.Id, m.HallId, m.Hall.Name, m.StartsAt, m.EndsAt, m.Reason, m.RecordedBy,
            db.Users.Where(u => u.Id == m.RecordedBy).Select(u => u.FullName).FirstOrDefault(),
            m.CreatedAt, m.UpdatedAt));

    public Task<PagedResult<MaintenanceDto>> ListAsync(MaintenanceQuery query, CancellationToken ct)
    {
        var q = db.HallMaintenance.AsNoTracking();
        if (query.HallId is { } hallId) q = q.Where(m => m.HallId == hallId);
        if (query.From is { } from)
        {
            var fromUtc = from.ToUniversalTime();
            q = q.Where(m => m.EndsAt > fromUtc);
        }
        if (query.To is { } to)
        {
            var toUtc = to.ToUniversalTime();
            q = q.Where(m => m.StartsAt < toUtc);
        }
        if (query.SearchPattern is { } s)
            q = q.Where(m => EF.Functions.ILike(m.Reason, s) || EF.Functions.ILike(m.Hall.Name, s));

        return Query(q.OrderByDescending(m => m.StartsAt)).ToPagedAsync(query, ct);
    }

    public async Task<MaintenanceDto> GetAsync(Guid id, CancellationToken ct)
    {
        var record = await Query(db.HallMaintenance.AsNoTracking().Where(m => m.Id == id)).FirstOrDefaultAsync(ct)
                     ?? throw new NotFoundException("Maintenance", id);

        return record with
        {
            AffectedClasses = await impact.AffectedAsync(record.HallId, record.StartsAt, record.EndsAt, ct)
        };
    }

    public async Task<MaintenanceDto> CreateAsync(MaintenanceRequest request, string? userId, CancellationToken ct)
    {
        await ThrowIfOverlapsAsync(request, exceptId: null, ct);

        var entity = new HallMaintenance { RecordedBy = userId };
        Apply(entity, request);
        db.HallMaintenance.Add(entity);
        await db.SaveChangesAsync(ct);
        return await GetAsync(entity.Id, ct);
    }

    public async Task<MaintenanceDto> UpdateAsync(Guid id, MaintenanceRequest request, CancellationToken ct)
    {
        var entity = await db.HallMaintenance.FindAsync([id], ct) ?? throw new NotFoundException("Maintenance", id);
        await ThrowIfOverlapsAsync(request, exceptId: id, ct);

        Apply(entity, request);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.HallMaintenance.FindAsync([id], ct) ?? throw new NotFoundException("Maintenance", id);
        db.HallMaintenance.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>One hall cannot have two maintenance periods that overlap; extend the existing one instead.</summary>
    private async Task ThrowIfOverlapsAsync(MaintenanceRequest r, Guid? exceptId, CancellationToken ct)
    {
        var starts = r.StartsAt.ToUniversalTime();
        var ends = r.EndsAt.ToUniversalTime();

        var clash = await db.HallMaintenance.AsNoTracking()
            .Where(m => m.HallId == r.HallId && m.Id != exceptId && m.StartsAt < ends && starts < m.EndsAt)
            .Select(m => new { m.StartsAt, m.EndsAt, m.Reason })
            .FirstOrDefaultAsync(ct);

        if (clash is not null)
        {
            throw new OverlapException(
                $"This hall already has maintenance from {clash.StartsAt:yyyy-MM-dd HH:mm} to " +
                $"{clash.EndsAt:yyyy-MM-dd HH:mm} UTC ({clash.Reason}). Change that record instead.");
        }
    }

    private static void Apply(HallMaintenance entity, MaintenanceRequest request)
    {
        entity.HallId = request.HallId;
        entity.StartsAt = request.StartsAt.ToUniversalTime(); // timestamptz columns take UTC only
        entity.EndsAt = request.EndsAt.ToUniversalTime();
        entity.Reason = request.Reason.Trim();
    }
}
