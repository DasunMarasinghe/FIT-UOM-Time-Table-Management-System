using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;

namespace Timetable.Api.Services.Academic;

public class CalendarEventService(ApplicationDbContext db)
    : ICrudService<CalendarEventDto, CalendarEventRequest, CalendarEventQuery>
{
    private static readonly Expression<Func<AcademicCalendarEvent, CalendarEventDto>> ToDto =
        e => new CalendarEventDto(e.Id, e.SemesterId, e.StartsOn, e.EndsOn, e.Type, e.Name, e.CreatedAt, e.UpdatedAt);

    public Task<PagedResult<CalendarEventDto>> ListAsync(CalendarEventQuery query, CancellationToken ct)
    {
        var q = db.AcademicCalendarEvents.AsNoTracking();
        if (query.SemesterId is { } semesterId) q = q.Where(e => e.SemesterId == semesterId);
        if (query.Type is { } type) q = q.Where(e => e.Type == type);
        if (query.SearchPattern is { } p) q = q.Where(e => EF.Functions.ILike(e.Name, p));

        return q.OrderBy(e => e.StartsOn).Select(ToDto).ToPagedAsync(query, ct);
    }

    public async Task<CalendarEventDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.AcademicCalendarEvents.AsNoTracking().Where(e => e.Id == id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Calendar event", id);

    public async Task<CalendarEventDto> CreateAsync(CalendarEventRequest request, CancellationToken ct)
    {
        var entity = new AcademicCalendarEvent();
        Apply(entity, request);
        db.AcademicCalendarEvents.Add(entity);
        await db.SaveChangesAsync(ct);
        return await GetAsync(entity.Id, ct);
    }

    public async Task<CalendarEventDto> UpdateAsync(Guid id, CalendarEventRequest request, CancellationToken ct)
    {
        var entity = await db.AcademicCalendarEvents.FindAsync([id], ct) ?? throw new NotFoundException("Calendar event", id);
        Apply(entity, request);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.AcademicCalendarEvents.FindAsync([id], ct) ?? throw new NotFoundException("Calendar event", id);
        db.AcademicCalendarEvents.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private static void Apply(AcademicCalendarEvent entity, CalendarEventRequest request)
    {
        entity.SemesterId = request.SemesterId;
        entity.StartsOn = request.StartsOn;
        entity.EndsOn = request.EndsOn;
        entity.Type = request.Type;
        entity.Name = request.Name.Trim();
    }
}
