using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;

namespace Timetable.Api.Services.Academic;

public class LecturerService(ApplicationDbContext db)
    : ICrudService<LecturerDto, LecturerRequest, LecturerQuery>
{
    private static readonly Expression<Func<Lecturer, LecturerDto>> ToDto =
        l => new LecturerDto(l.Id, l.FullName, l.Email, l.UserId, l.DepartmentId, l.Department.Code,
            l.Title, l.MaxWeeklyHours, l.CreatedAt, l.UpdatedAt);

    public Task<PagedResult<LecturerDto>> ListAsync(LecturerQuery query, CancellationToken ct)
    {
        var q = db.Lecturers.AsNoTracking();
        if (query.DepartmentId is { } departmentId) q = q.Where(l => l.DepartmentId == departmentId);
        if (query.SearchPattern is { } p)
            q = q.Where(l => EF.Functions.ILike(l.FullName, p) || (l.Email != null && EF.Functions.ILike(l.Email, p)));

        return q.OrderBy(l => l.FullName).Select(ToDto).ToPagedAsync(query, ct);
    }

    public async Task<LecturerDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.Lecturers.AsNoTracking().Where(l => l.Id == id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Lecturer", id);

    public async Task<LecturerDto> CreateAsync(LecturerRequest request, CancellationToken ct)
    {
        var entity = new Lecturer();
        Apply(entity, request);
        db.Lecturers.Add(entity);
        await db.SaveChangesAsync(ct);
        return await GetAsync(entity.Id, ct);
    }

    public async Task<LecturerDto> UpdateAsync(Guid id, LecturerRequest request, CancellationToken ct)
    {
        var entity = await db.Lecturers.FindAsync([id], ct) ?? throw new NotFoundException("Lecturer", id);
        Apply(entity, request);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Lecturers.FindAsync([id], ct) ?? throw new NotFoundException("Lecturer", id);
        DeleteGuard.ThrowIfInUse(entity.FullName,
            (await db.Allocations.CountAsync(a => a.LecturerId == id, ct), "allocation", "allocations"),
            (await db.Sessions.CountAsync(s => s.LecturerId == id, ct), "class session", "class sessions"),
            (await db.LecturerAvailability.CountAsync(a => a.LecturerId == id, ct), "availability window", "availability windows"));

        db.Lecturers.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private static void Apply(Lecturer entity, LecturerRequest request)
    {
        entity.FullName = request.FullName.Trim();
        entity.Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim().ToLowerInvariant();
        entity.UserId = string.IsNullOrWhiteSpace(request.UserId) ? null : request.UserId;
        entity.DepartmentId = request.DepartmentId;
        entity.Title = request.Title.Trim();
        entity.MaxWeeklyHours = request.MaxWeeklyHours;
    }
}
