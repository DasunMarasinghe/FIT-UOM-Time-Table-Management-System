using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Audit;
using Timetable.Api.Data;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Services.Audit;

/// <summary>Reads the audit log (Member 1). Entries are written by AuditInterceptor.</summary>
public sealed class AuditLogService(ApplicationDbContext db)
{
    public async Task<PagedResult<AuditEntryDto>> ListAsync(AuditQuery query, CancellationToken ct)
    {
        var q = db.AuditEntries.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.EntityType)) q = q.Where(a => a.EntityType == query.EntityType);
        if (query.Action is { } action) q = q.Where(a => a.Action == action);
        if (query.From is { } from)
        {
            var start = SriLankaTime.ToUtc(from, TimeOnly.MinValue);
            q = q.Where(a => a.OccurredAt >= start);
        }
        if (query.To is { } to)
        {
            var end = SriLankaTime.ToUtc(to.AddDays(1), TimeOnly.MinValue);
            q = q.Where(a => a.OccurredAt < end);
        }
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var upper = query.Search.Trim().ToUpperInvariant();
            q = q.Where(a => a.ActorName.ToUpper().Contains(upper) || a.EntityName.ToUpper().Contains(upper));
        }

        // Ids are UUID v7, so they sort by time (newest first).
        var page = await q.OrderByDescending(a => a.Id).ToPagedAsync(query, ct);

        return new PagedResult<AuditEntryDto>(
            page.Items.Select(a => new AuditEntryDto(
                a.Id, a.OccurredAt, a.ActorName, a.Action, a.EntityType, a.EntityName,
                JsonSerializer.Deserialize<List<AuditChange>>(a.Changes) ?? [])).ToList(),
            page.Page, page.PageSize, page.Total);
    }
}
