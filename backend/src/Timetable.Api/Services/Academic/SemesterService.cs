using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;

namespace Timetable.Api.Services.Academic;

public class SemesterService(ApplicationDbContext db)
    : ICrudService<SemesterDto, SemesterRequest, SemesterQuery>
{
    private static readonly Expression<Func<Semester, SemesterDto>> ToDto =
        s => new SemesterDto(s.Id, s.AcademicYear, s.Number, s.StartDate, s.EndDate, s.WeekPattern, s.Status, s.CreatedAt, s.UpdatedAt);

    public Task<PagedResult<SemesterDto>> ListAsync(SemesterQuery query, CancellationToken ct)
    {
        var q = db.Semesters.AsNoTracking();
        if (query.Status is { } status) q = q.Where(s => s.Status == status);
        if (!string.IsNullOrWhiteSpace(query.AcademicYear)) q = q.Where(s => s.AcademicYear == query.AcademicYear);
        if (query.SearchPattern is { } p) q = q.Where(s => EF.Functions.ILike(s.AcademicYear, p));

        return q.OrderByDescending(s => s.StartDate).Select(ToDto).ToPagedAsync(query, ct);
    }

    public async Task<SemesterDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.Semesters.AsNoTracking().Where(s => s.Id == id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Semester", id);

    public async Task<SemesterDto> CreateAsync(SemesterRequest request, CancellationToken ct)
    {
        var entity = new Semester();
        Apply(entity, request);
        db.Semesters.Add(entity);
        await db.SaveChangesAsync(ct);
        return await GetAsync(entity.Id, ct);
    }

    // Status rules (activation refused while clashes remain, CLOSED freezes the timetable) come in a later sprint.
    // For now the database only guarantees that one semester at most is ACTIVE.
    public async Task<SemesterDto> UpdateAsync(Guid id, SemesterRequest request, CancellationToken ct)
    {
        var entity = await db.Semesters.FindAsync([id], ct) ?? throw new NotFoundException("Semester", id);
        Apply(entity, request);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Semesters.FindAsync([id], ct) ?? throw new NotFoundException("Semester", id);
        var label = $"Semester {entity.AcademicYear} S{entity.Number}";

        if (entity.Status == SemesterStatus.Active)
            throw new ConflictException("SEMESTER_ACTIVE", "Semester is active",
                $"{label} is ACTIVE and cannot be deleted. Close it first.");

        DeleteGuard.ThrowIfInUse(label,
            (await db.Offerings.CountAsync(o => o.SemesterId == id, ct), "offering", "offerings"));

        // Calendar events belong to the semester, so they are soft-deleted with it.
        var events = await db.AcademicCalendarEvents.Where(e => e.SemesterId == id).ToListAsync(ct);
        db.AcademicCalendarEvents.RemoveRange(events);
        db.Semesters.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private static void Apply(Semester entity, SemesterRequest request)
    {
        entity.AcademicYear = request.AcademicYear.Trim();
        entity.Number = request.Number;
        entity.StartDate = request.StartDate;
        entity.EndDate = request.EndDate;
        entity.WeekPattern = request.WeekPattern;
        entity.Status = request.Status;
    }
}
