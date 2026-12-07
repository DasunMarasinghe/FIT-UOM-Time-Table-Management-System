using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;

namespace Timetable.Api.Services.Academic;

public class DepartmentService(ApplicationDbContext db)
    : ICrudService<DepartmentDto, DepartmentRequest, PageQuery>
{
    private static readonly Expression<Func<Department, DepartmentDto>> ToDto =
        d => new DepartmentDto(d.Id, d.Code, d.Name, d.CreatedAt, d.UpdatedAt);

    public Task<PagedResult<DepartmentDto>> ListAsync(PageQuery query, CancellationToken ct)
    {
        var q = db.Departments.AsNoTracking();
        if (query.SearchPattern is { } s)
            q = q.Where(d => EF.Functions.ILike(d.Code, s) || EF.Functions.ILike(d.Name, s));

        return q.OrderBy(d => d.Code).Select(ToDto).ToPagedAsync(query, ct);
    }

    public async Task<DepartmentDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.Departments.AsNoTracking().Where(d => d.Id == id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Department", id);

    public async Task<DepartmentDto> CreateAsync(DepartmentRequest request, CancellationToken ct)
    {
        var entity = new Department();
        Apply(entity, request);
        db.Departments.Add(entity);
        await db.SaveChangesAsync(ct);
        return await GetAsync(entity.Id, ct);
    }

    public async Task<DepartmentDto> UpdateAsync(Guid id, DepartmentRequest request, CancellationToken ct)
    {
        var entity = await db.Departments.FindAsync([id], ct) ?? throw new NotFoundException("Department", id);
        Apply(entity, request);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Departments.FindAsync([id], ct) ?? throw new NotFoundException("Department", id);

        DeleteGuard.ThrowIfInUse(entity.Code,
            (await db.DegreeProgrammes.CountAsync(p => p.DepartmentId == id, ct), "degree programme", "degree programmes"),
            (await db.Subjects.CountAsync(s => s.DepartmentId == id, ct), "subject", "subjects"),
            (await db.Lecturers.CountAsync(l => l.DepartmentId == id, ct), "lecturer", "lecturers"));

        db.Departments.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private static void Apply(Department entity, DepartmentRequest request)
    {
        entity.Code = request.Code.Trim();
        entity.Name = request.Name.Trim();
    }
}
