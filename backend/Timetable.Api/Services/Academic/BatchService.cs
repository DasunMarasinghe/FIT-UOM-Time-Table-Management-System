using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;

namespace Timetable.Api.Services.Academic;

public class BatchService(ApplicationDbContext db)
    : ICrudService<BatchDto, BatchRequest, BatchQuery>
{
    private static readonly Expression<Func<Batch, BatchDto>> ToDto =
        b => new BatchDto(b.Id, b.Name, b.DegreeProgrammeId, b.DegreeProgramme.Code, b.IntakeYear, b.Size, b.CreatedAt, b.UpdatedAt);

    public Task<PagedResult<BatchDto>> ListAsync(BatchQuery query, CancellationToken ct)
    {
        var q = db.Batches.AsNoTracking();
        if (query.DegreeProgrammeId is { } programmeId) q = q.Where(b => b.DegreeProgrammeId == programmeId);
        if (query.IntakeYear is { } year) q = q.Where(b => b.IntakeYear == year);
        if (query.SearchPattern is { } s) q = q.Where(b => EF.Functions.ILike(b.Name, s));

        return q.OrderByDescending(b => b.IntakeYear).ThenBy(b => b.Name).Select(ToDto).ToPagedAsync(query, ct);
    }

    public async Task<BatchDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.Batches.AsNoTracking().Where(b => b.Id == id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Batch", id);

    public async Task<BatchDto> CreateAsync(BatchRequest request, CancellationToken ct)
    {
        var entity = new Batch();
        Apply(entity, request);
        db.Batches.Add(entity);
        await db.SaveChangesAsync(ct);
        return await GetAsync(entity.Id, ct);
    }

    public async Task<BatchDto> UpdateAsync(Guid id, BatchRequest request, CancellationToken ct)
    {
        var entity = await db.Batches.FindAsync([id], ct) ?? throw new NotFoundException("Batch", id);
        Apply(entity, request);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Batches.FindAsync([id], ct) ?? throw new NotFoundException("Batch", id);

        DeleteGuard.ThrowIfInUse(entity.Name,
            (await db.Offerings.CountAsync(o => o.BatchId == id, ct), "offering", "offerings"));

        db.Batches.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private static void Apply(Batch entity, BatchRequest request)
    {
        entity.Name = request.Name.Trim();
        entity.DegreeProgrammeId = request.DegreeProgrammeId;
        entity.IntakeYear = request.IntakeYear;
        entity.Size = request.Size;
    }
}
