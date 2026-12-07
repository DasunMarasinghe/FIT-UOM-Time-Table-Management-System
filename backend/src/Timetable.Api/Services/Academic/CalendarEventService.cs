using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;

namespace Timetable.Api.Services.Academic;

/// <summary>
/// Holidays, exam weeks and study weeks. Events of a CLOSED semester cannot change.
/// Every change clears that semester's cached calendar. Classes already generated are not moved:
/// add events before planning the timetable.
/// </summary>
public class CalendarEventService(ApplicationDbContext db, AcademicCalendarCache calendarCache)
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
        await AcademicGuards.EnsureSemesterOpenAsync(db, request.SemesterId, ct);

        var entity = new AcademicCalendarEvent();
        Apply(entity, request);
        db.AcademicCalendarEvents.Add(entity);
        await db.SaveChangesAsync(ct);
        calendarCache.Invalidate(entity.SemesterId);
        return await GetAsync(entity.Id, ct);
    }

    public async Task<CalendarEventDto> UpdateAsync(Guid id, CalendarEventRequest request, CancellationToken ct)
    {
        var entity = await db.AcademicCalendarEvents.FindAsync([id], ct) ?? throw new NotFoundException("Calendar event", id);
        var oldSemesterId = entity.SemesterId;
        await AcademicGuards.EnsureSemesterOpenAsync(db, oldSemesterId, ct);
        await AcademicGuards.EnsureSemesterOpenAsync(db, request.SemesterId, ct);

        Apply(entity, request);
        await db.SaveChangesAsync(ct);
        calendarCache.Invalidate(oldSemesterId);
        calendarCache.Invalidate(entity.SemesterId);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.AcademicCalendarEvents.FindAsync([id], ct) ?? throw new NotFoundException("Calendar event", id);
        await AcademicGuards.EnsureSemesterOpenAsync(db, entity.SemesterId, ct);

        db.AcademicCalendarEvents.Remove(entity);
        await db.SaveChangesAsync(ct);
        calendarCache.Invalidate(entity.SemesterId);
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
