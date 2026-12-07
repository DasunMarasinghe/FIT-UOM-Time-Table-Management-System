using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Halls;
using Timetable.Api.Data;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Services.Academic;

namespace Timetable.Api.Services.Halls;

/// <summary>The kinds of equipment halls can have ("Projector", "Smart board").</summary>
public class EquipmentService(ApplicationDbContext db) : ICrudService<EquipmentDto, EquipmentRequest, PageQuery>
{
    private static readonly Expression<Func<Equipment, EquipmentDto>> ToDto =
        e => new EquipmentDto(e.Id, e.Name, e.CreatedAt, e.UpdatedAt);

    public Task<PagedResult<EquipmentDto>> ListAsync(PageQuery query, CancellationToken ct)
    {
        var q = db.Equipment.AsNoTracking();
        if (query.SearchPattern is { } s) q = q.Where(e => EF.Functions.ILike(e.Name, s));
        return q.OrderBy(e => e.Name).Select(ToDto).ToPagedAsync(query, ct);
    }

    public async Task<EquipmentDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.Equipment.AsNoTracking().Where(e => e.Id == id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Equipment", id);

    public async Task<EquipmentDto> CreateAsync(EquipmentRequest request, CancellationToken ct)
    {
        var entity = new Equipment { Name = request.Name.Trim() };
        db.Equipment.Add(entity);
        await db.SaveChangesAsync(ct);
        return await GetAsync(entity.Id, ct);
    }

    public async Task<EquipmentDto> UpdateAsync(Guid id, EquipmentRequest request, CancellationToken ct)
    {
        var entity = await db.Equipment.FindAsync([id], ct) ?? throw new NotFoundException("Equipment", id);
        entity.Name = request.Name.Trim();
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Equipment.FindAsync([id], ct) ?? throw new NotFoundException("Equipment", id);

        DeleteGuard.ThrowIfInUse(entity.Name,
            (await db.HallEquipment.CountAsync(e => e.EquipmentId == id, ct), "hall", "halls"));

        db.Equipment.Remove(entity);
        await db.SaveChangesAsync(ct);
    }
}
