using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Halls;
using Timetable.Api.Data;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Services.Academic;

namespace Timetable.Api.Services.Halls;

public class HallService(ApplicationDbContext db) : ICrudService<HallDto, HallRequest, HallQuery>
{
    private static readonly Expression<Func<Hall, HallDto>> ToDto =
        h => new HallDto(h.Id, h.Name, h.BuildingId, h.Building.Name, h.Capacity, h.HallType, h.CreatedAt, h.UpdatedAt);

    public Task<PagedResult<HallDto>> ListAsync(HallQuery query, CancellationToken ct)
    {
        var q = db.Halls.AsNoTracking();
        if (query.BuildingId is { } buildingId) q = q.Where(h => h.BuildingId == buildingId);
        if (query.HallType is { } hallType) q = q.Where(h => h.HallType == hallType);
        if (query.MinCapacity is { } minCapacity) q = q.Where(h => h.Capacity >= minCapacity);
        if (query.SearchPattern is { } s)
            q = q.Where(h => EF.Functions.ILike(h.Name, s) || EF.Functions.ILike(h.Building.Name, s));

        return q.OrderBy(h => h.Name).Select(ToDto).ToPagedAsync(query, ct);
    }

    public async Task<HallDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.Halls.AsNoTracking().Where(h => h.Id == id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Hall", id);

    public async Task<HallDto> CreateAsync(HallRequest request, CancellationToken ct)
    {
        var entity = new Hall();
        Apply(entity, request);
        db.Halls.Add(entity);
        await db.SaveChangesAsync(ct);
        return await GetAsync(entity.Id, ct);
    }

    // TODO(Member 1): a hall manager may only change halls in their own building (CanManageHall).
    public async Task<HallDto> UpdateAsync(Guid id, HallRequest request, CancellationToken ct)
    {
        var entity = await db.Halls.FindAsync([id], ct) ?? throw new NotFoundException("Hall", id);
        Apply(entity, request);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Halls.FindAsync([id], ct) ?? throw new NotFoundException("Hall", id);

        DeleteGuard.ThrowIfInUse(entity.Name,
            (await db.Sessions.CountAsync(s => s.HallId == id, ct), "class session", "class sessions"),
            (await db.HallEquipment.CountAsync(e => e.HallId == id, ct), "equipment record", "equipment records"),
            (await db.HallAvailability.CountAsync(a => a.HallId == id, ct), "opening-hours window", "opening-hours windows"),
            (await db.HallMaintenance.CountAsync(m => m.HallId == id, ct), "maintenance record", "maintenance records"));

        db.Halls.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private static void Apply(Hall entity, HallRequest request)
    {
        entity.Name = request.Name.Trim();
        entity.BuildingId = request.BuildingId;
        entity.Capacity = request.Capacity;
        entity.HallType = request.HallType;
    }
}
