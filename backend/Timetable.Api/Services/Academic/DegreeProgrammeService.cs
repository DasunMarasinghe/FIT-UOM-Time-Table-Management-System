using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;

namespace Timetable.Api.Services.Academic;

public class DegreeProgrammeService(ApplicationDbContext db)
    : ICrudService<DegreeProgrammeDto, DegreeProgrammeRequest, DegreeProgrammeQuery>
{
    private static readonly Expression<Func<DegreeProgramme, DegreeProgrammeDto>> ToDto =
        p => new DegreeProgrammeDto(p.Id, p.Code, p.Name, p.DepartmentId, p.Department.Code, p.Status, p.CreatedAt, p.UpdatedAt);

    public Task<PagedResult<DegreeProgrammeDto>> ListAsync(DegreeProgrammeQuery query, CancellationToken ct)
    {
        var q = db.DegreeProgrammes.AsNoTracking();
        if (query.DepartmentId is { } departmentId) q = q.Where(p => p.DepartmentId == departmentId);
        if (query.Status is { } status) q = q.Where(p => p.Status == status);
        if (query.SearchPattern is { } s)
            q = q.Where(p => EF.Functions.ILike(p.Code, s) || EF.Functions.ILike(p.Name, s));

        return q.OrderBy(p => p.Code).Select(ToDto).ToPagedAsync(query, ct);
    }

    public async Task<DegreeProgrammeDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.DegreeProgrammes.AsNoTracking().Where(p => p.Id == id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Degree programme", id);

    public async Task<DegreeProgrammeDto> CreateAsync(DegreeProgrammeRequest request, CancellationToken ct)
    {
        var entity = new DegreeProgramme();
        Apply(entity, request);
        db.DegreeProgrammes.Add(entity);
        await db.SaveChangesAsync(ct);
        return await GetAsync(entity.Id, ct);
    }

    public async Task<DegreeProgrammeDto> UpdateAsync(Guid id, DegreeProgrammeRequest request, CancellationToken ct)
    {
        var entity = await db.DegreeProgrammes.FindAsync([id], ct) ?? throw new NotFoundException("Degree programme", id);
        Apply(entity, request);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.DegreeProgrammes.FindAsync([id], ct) ?? throw new NotFoundException("Degree programme", id);

        DeleteGuard.ThrowIfInUse(entity.Code,
            (await db.Batches.CountAsync(b => b.DegreeProgrammeId == id, ct), "batch", "batches"));

        db.DegreeProgrammes.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private static void Apply(DegreeProgramme entity, DegreeProgrammeRequest request)
    {
        entity.Code = request.Code.Trim();
        entity.Name = request.Name.Trim();
        entity.DepartmentId = request.DepartmentId;
        entity.Status = request.Status;
    }
}
