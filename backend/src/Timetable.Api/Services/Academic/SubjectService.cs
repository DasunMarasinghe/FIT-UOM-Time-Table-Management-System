using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Services.Academic;

public class SubjectService(ApplicationDbContext db)
    : ICrudService<SubjectDto, SubjectRequest, SubjectQuery>
{
    private static readonly Expression<Func<Subject, SubjectDto>> ToDto =
        s => new SubjectDto(s.Id, s.Code, s.Name, s.DepartmentId, s.Department.Code, s.Credits, s.WeeklyHours, s.CreatedAt, s.UpdatedAt);

    public Task<PagedResult<SubjectDto>> ListAsync(SubjectQuery query, CancellationToken ct)
    {
        var q = db.Subjects.AsNoTracking();
        if (query.DepartmentId is { } departmentId) q = q.Where(s => s.DepartmentId == departmentId);
        if (query.SearchPattern is { } p)
            q = q.Where(s => EF.Functions.ILike(s.Code, p) || EF.Functions.ILike(s.Name, p));

        return q.OrderBy(s => s.Code).Select(ToDto).ToPagedAsync(query, ct);
    }

    public async Task<SubjectDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.Subjects.AsNoTracking().Where(s => s.Id == id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Subject", id);

    public async Task<SubjectDto> CreateAsync(SubjectRequest request, CancellationToken ct)
    {
        var entity = new Subject();
        Apply(entity, request);
        db.Subjects.Add(entity);
        await db.SaveChangesAsync(ct);
        return await GetAsync(entity.Id, ct);
    }

    public async Task<SubjectDto> UpdateAsync(Guid id, SubjectRequest request, CancellationToken ct)
    {
        var entity = await db.Subjects.FindAsync([id], ct) ?? throw new NotFoundException("Subject", id);
        Apply(entity, request);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Subjects.FindAsync([id], ct) ?? throw new NotFoundException("Subject", id);

        // e.g. "IN2101 has 2 offerings and 28 classes."
        DeleteGuard.ThrowIfInUse(entity.Code,
            (await db.Offerings.CountAsync(o => o.SubjectId == id, ct), "offering", "offerings"),
            (await db.Occurrences.CountAsync(
                o => o.Session.Offering.SubjectId == id && o.Status != OccurrenceStatus.Cancelled, ct), "class", "classes"));

        db.Subjects.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private static void Apply(Subject entity, SubjectRequest request)
    {
        entity.Code = request.Code.Trim();
        entity.Name = request.Name.Trim();
        entity.DepartmentId = request.DepartmentId;
        entity.Credits = request.Credits;
        entity.WeeklyHours = request.WeeklyHours;
    }
}
