using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;
using Timetable.Application.Academic;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Services.Academic;

/// <summary>
/// Semesters and their status rules:
/// <list type="bullet">
/// <item>Status only moves forward: DRAFT → ACTIVE → CLOSED. A CLOSED semester cannot change at all.</item>
/// <item>Only one semester can be ACTIVE (also guaranteed by a unique index).</item>
/// <item>Activating is refused while clashes remain: a session with no classes, which rollover leaves
///   behind when a copied class no longer fits.</item>
/// <item>Dates, academic year and number cannot change once the semester has class sessions,
///   because its dated classes were generated from those dates.</item>
/// </list>
/// </summary>
public class SemesterService(ApplicationDbContext db, AcademicCalendar calendar, AcademicCalendarCache calendarCache)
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
        // A new semester starts as DRAFT (or ACTIVE, for a system's first semester); never CLOSED.
        if (request.Status == SemesterStatus.Closed)
            throw new ConflictException("INVALID_STATUS_CHANGE", "Invalid status",
                "A new semester cannot be CLOSED. Create it as DRAFT.");
        if (request.Status == SemesterStatus.Active)
            await EnsureNoOtherActiveAsync(null, ct);

        var entity = new Semester();
        Apply(entity, request);
        db.Semesters.Add(entity);
        await db.SaveChangesAsync(ct);
        return await GetAsync(entity.Id, ct);
    }

    public async Task<SemesterDto> UpdateAsync(Guid id, SemesterRequest request, CancellationToken ct)
    {
        var entity = await db.Semesters.FindAsync([id], ct) ?? throw new NotFoundException("Semester", id);
        var label = Label(entity);

        if (entity.Status == SemesterStatus.Closed)
            throw AcademicGuards.SemesterClosed(label);

        EnsureForwardOnly(entity.Status, request.Status, label);

        var datesChange = entity.StartDate != request.StartDate || entity.EndDate != request.EndDate
                          || entity.AcademicYear != request.AcademicYear.Trim() || entity.Number != request.Number;
        if (datesChange && await db.Sessions.AnyAsync(s => s.Offering.SemesterId == id, ct))
            throw new ConflictException("SEMESTER_HAS_CLASSES", "Semester has classes",
                $"{label} already has class sessions, so its dates, year and number cannot change.");

        if (entity.Status == SemesterStatus.Draft && request.Status == SemesterStatus.Active)
        {
            await EnsureNoUnresolvedClashesAsync(id, label, ct);
            await EnsureNoOtherActiveAsync(id, ct);
        }

        Apply(entity, request);
        await db.SaveChangesAsync(ct);
        calendarCache.Invalidate(id);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var entity = await db.Semesters.FindAsync([id], ct) ?? throw new NotFoundException("Semester", id);
        var label = Label(entity);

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
        calendarCache.Invalidate(id);
    }

    /// <summary>The semester's numbered teaching weeks (GET /semesters/{id}/teaching-weeks).</summary>
    public async Task<IReadOnlyList<TeachingWeekDto>> GetTeachingWeeksAsync(Guid id, CancellationToken ct)
    {
        var semester = await calendar.LoadAsync(id, ct);

        return semester.Weeks
            .Select(w =>
            {
                var days = Enumerable.Range(0, 7)
                    .Select(w.Monday.AddDays)
                    .Where(d => TeachingCalendar.IsTeachingDay(d, semester.Start, semester.End, semester.Periods))
                    .ToList();
                return new TeachingWeekDto(w.Number, w.Monday, w.Monday.AddDays(6), w.Number % 2 == 1 ? "ODD" : "EVEN", days);
            })
            .ToList();
    }

    // ---------- rules ----------

    private static string Label(Semester s) => $"Semester {s.AcademicYear} S{s.Number}";

    private static void EnsureForwardOnly(SemesterStatus from, SemesterStatus to, string label)
    {
        var allowed = from == to
                      || (from == SemesterStatus.Draft && to == SemesterStatus.Active)
                      || (from == SemesterStatus.Active && to == SemesterStatus.Closed);
        if (!allowed)
            throw new ConflictException("INVALID_STATUS_CHANGE", "Invalid status change",
                $"{label} cannot go from {Name(from)} to {Name(to)}. Status only moves DRAFT → ACTIVE → CLOSED.");
    }

    private async Task EnsureNoOtherActiveAsync(Guid? exceptId, CancellationToken ct)
    {
        var active = await db.Semesters.AsNoTracking()
            .Where(s => s.Status == SemesterStatus.Active && s.Id != exceptId)
            .Select(s => new { s.AcademicYear, s.Number })
            .FirstOrDefaultAsync(ct);

        if (active is not null)
            throw new ConflictException("ANOTHER_SEMESTER_ACTIVE", "Another semester is active",
                $"Semester {active.AcademicYear} S{active.Number} is ACTIVE. Close it before activating another one.");
    }

    private async Task EnsureNoUnresolvedClashesAsync(Guid id, string label, CancellationToken ct)
    {
        var unresolved = await db.Sessions.AsNoTracking()
            .Where(s => s.Offering.SemesterId == id)
            .Where(s => !s.Occurrences.Any(o => o.Status != OccurrenceStatus.Cancelled))
            .OrderBy(s => s.Offering.Subject.Code)
            .Select(s => s.Offering.Subject.Code + " for " + s.Offering.Batch.Name)
            .ToListAsync(ct);

        if (unresolved.Count == 0) return;

        var shown = string.Join(", ", unresolved.Take(5)) + (unresolved.Count > 5 ? $" and {unresolved.Count - 5} more" : "");
        throw new ConflictException("UNRESOLVED_CLASHES", "Clashes remain",
            $"{label} cannot be activated: {unresolved.Count} session(s) have no classes because they clash ({shown}). " +
            "Move them to a free hall or time first.");
    }

    private static string Name(SemesterStatus status) => status.ToString().ToUpperInvariant();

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
