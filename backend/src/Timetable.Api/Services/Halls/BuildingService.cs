using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Halls;
using Timetable.Api.Data;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Services.Academic;

namespace Timetable.Api.Services.Halls;

public class BuildingService(ApplicationDbContext db) : ICrudService<BuildingDto, BuildingRequest, PageQuery>
{
    private IQueryable<BuildingDto> Query(IQueryable<Building> buildings) =>
        buildings.Select(b => new BuildingDto(
            b.Id, b.Name, b.Location, b.ManagerId,
            db.Users.Where(u => u.Id == b.ManagerId).Select(u => u.FullName).FirstOrDefault(),
            b.Halls.Count, b.CreatedAt, b.UpdatedAt));

    public Task<PagedResult<BuildingDto>> ListAsync(PageQuery query, CancellationToken ct)
    {
        var q = db.Buildings.AsNoTracking();
        if (query.SearchPattern is { } s)
            q = q.Where(b => EF.Functions.ILike(b.Name, s) || (b.Location != null && EF.Functions.ILike(b.Location, s)));

        return Query(q.OrderBy(b => b.Name)).ToPagedAsync(query, ct);
    }

    public async Task<BuildingDto> GetAsync(Guid id, CancellationToken ct) =>
        await Query(db.Buildings.AsNoTracking().Where(b => b.Id == id)).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Building", id);

    public async Task<BuildingDto> CreateAsync(BuildingRequest request, CancellationToken ct)
    {
        var entity = new Building();
        Apply(entity, request);
        db.Buildings.Add(entity);
        await db.SaveChangesAsync(ct);
        return await GetAsync(entity.Id, ct);
    }

    public async Task<BuildingDto> UpdateAsync(Guid id, BuildingRequest request, CancellationToken ct)
    {
        var entity = await db.Buildings.FindAsync([id], ct) ?? throw new NotFoundException("Building", id);
        Apply(entity, request);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Buildings.FindAsync([id], ct) ?? throw new NotFoundException("Building", id);

        DeleteGuard.ThrowIfInUse(entity.Name,
            (await db.Halls.CountAsync(h => h.BuildingId == id, ct), "hall", "halls"));

        db.Buildings.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private static void Apply(Building entity, BuildingRequest request)
    {
        entity.Name = request.Name.Trim();
        entity.Location = string.IsNullOrWhiteSpace(request.Location) ? null : request.Location.Trim();
        entity.ManagerId = string.IsNullOrWhiteSpace(request.ManagerId) ? null : request.ManagerId;
    }
}
