using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;

namespace Timetable.Api.Services.Academic;

public class OfferingService(ApplicationDbContext db)
    : ICrudService<OfferingDto, OfferingRequest, OfferingQuery>
{
    private static readonly Expression<Func<Offering, OfferingDto>> ToDto =
        o => new OfferingDto(o.Id, o.SemesterId, o.SubjectId, o.Subject.Code, o.Subject.Name,
            o.BatchId, o.Batch.Name, o.ExpectedStudents, o.CreatedAt, o.UpdatedAt);

    public Task<PagedResult<OfferingDto>> ListAsync(OfferingQuery query, CancellationToken ct)
    {
        var q = db.Offerings.AsNoTracking();
        if (query.SemesterId is { } semesterId) q = q.Where(o => o.SemesterId == semesterId);
        if (query.BatchId is { } batchId) q = q.Where(o => o.BatchId == batchId);
        if (query.SubjectId is { } subjectId) q = q.Where(o => o.SubjectId == subjectId);
        if (query.SearchPattern is { } p)
            q = q.Where(o => EF.Functions.ILike(o.Subject.Code, p) || EF.Functions.ILike(o.Subject.Name, p)
                             || EF.Functions.ILike(o.Batch.Name, p));

        return q.OrderBy(o => o.Subject.Code).ThenBy(o => o.Batch.Name).Select(ToDto).ToPagedAsync(query, ct);
    }

    public async Task<OfferingDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.Offerings.AsNoTracking().Where(o => o.Id == id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Offering", id);

    public async Task<OfferingDto> CreateAsync(OfferingRequest request, CancellationToken ct)
    {
        await AcademicGuards.EnsureSemesterOpenAsync(db, request.SemesterId, ct);

        var entity = new Offering();
        Apply(entity, request);
        db.Offerings.Add(entity);
        await db.SaveChangesAsync(ct);
        return await GetAsync(entity.Id, ct);
    }

    public async Task<OfferingDto> UpdateAsync(Guid id, OfferingRequest request, CancellationToken ct)
    {
        var entity = await db.Offerings.FindAsync([id], ct) ?? throw new NotFoundException("Offering", id);
        await AcademicGuards.EnsureSemesterOpenAsync(db, entity.SemesterId, ct);
        await AcademicGuards.EnsureSemesterOpenAsync(db, request.SemesterId, ct);

        // Sessions were generated for this subject, batch and semester; they cannot follow a move.
        var moves = entity.SemesterId != request.SemesterId || entity.SubjectId != request.SubjectId
                    || entity.BatchId != request.BatchId;
        if (moves && await db.Sessions.AnyAsync(s => s.OfferingId == id, ct))
            throw new ConflictException("OFFERING_HAS_CLASSES", "Offering has classes",
                "This offering already has class sessions, so its semester, subject and batch cannot change. " +
                "Only the expected number of students can.");

        Apply(entity, request);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Offerings.FindAsync([id], ct) ?? throw new NotFoundException("Offering", id);
        await AcademicGuards.EnsureSemesterOpenAsync(db, entity.SemesterId, ct);
        var label = await db.Offerings.Where(o => o.Id == id)
            .Select(o => o.Subject.Code + " for " + o.Batch.Name).FirstAsync(ct);

        DeleteGuard.ThrowIfInUse(label,
            (await db.Allocations.CountAsync(a => a.OfferingId == id, ct), "lecturer allocation", "lecturer allocations"),
            (await db.Sessions.CountAsync(s => s.OfferingId == id, ct), "class session", "class sessions"));

        db.Offerings.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private static void Apply(Offering entity, OfferingRequest request)
    {
        entity.SemesterId = request.SemesterId;
        entity.SubjectId = request.SubjectId;
        entity.BatchId = request.BatchId;
        entity.ExpectedStudents = request.ExpectedStudents;
    }
}
