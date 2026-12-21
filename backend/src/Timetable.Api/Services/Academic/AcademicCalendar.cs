using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Timetable.Api.Common.Errors;
using Timetable.Api.Data;
using Timetable.Application.Academic;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Services.Academic;

/// <summary>
/// The academic calendar engine (Member 2). Answers "on which real dates does this class happen?"
/// from a semester's dates and its calendar events (holidays, exam weeks, study weeks).
///
/// The date rules live in <see cref="TeachingCalendar"/> (pure, unit tested): weeks are walked from
/// the semester's first Monday, a week with no teaching day left is not numbered, odd/even weeks
/// follow that numbering, and a one-off date on a day off is refused.
///
/// Each semester's calendar is cached; <see cref="AcademicCalendarCache.Invalidate"/> is called
/// whenever a semester or one of its calendar events changes.
/// </summary>
public sealed class AcademicCalendar(ApplicationDbContext db, AcademicCalendarCache cache) : IAcademicCalendar
{
    public async Task<IReadOnlyList<DateOnly>> GetClassDatesAsync(
        Guid semesterId,
        DayOfWeek day,
        Recurrence recurrence,
        DateOnly? onceDate = null,
        CancellationToken cancellationToken = default)
    {
        var calendar = await LoadAsync(semesterId, cancellationToken);
        return TeachingCalendar.GetClassDates(
            calendar.Start, calendar.End, calendar.Periods, day, recurrence, onceDate);
    }

    /// <summary>The semester's teaching weeks, numbered from 1.</summary>
    public async Task<IReadOnlyList<TeachingWeek>> GetTeachingWeeksAsync(Guid semesterId, CancellationToken ct = default) =>
        (await LoadAsync(semesterId, ct)).Weeks;

    /// <summary>The teaching week a date falls in, or null if its week is not a teaching week.</summary>
    public async Task<int?> GetTeachingWeekAsync(Guid semesterId, DateOnly date, CancellationToken ct = default)
    {
        var monday = SriLankaTime.WeekStart(date);
        return (await LoadAsync(semesterId, ct)).Weeks.FirstOrDefault(w => w.Monday == monday)?.Number;
    }

    /// <summary>True when regular classes can happen on this date.</summary>
    public async Task<bool> IsTeachingDayAsync(Guid semesterId, DateOnly date, CancellationToken ct = default)
    {
        var calendar = await LoadAsync(semesterId, ct);
        return TeachingCalendar.IsTeachingDay(date, calendar.Start, calendar.End, calendar.Periods);
    }

    /// <summary>The semester's dates and days off, from the cache or the database.</summary>
    public async Task<SemesterCalendar> LoadAsync(Guid semesterId, CancellationToken ct = default)
    {
        if (cache.TryGet(semesterId, out var cached)) return cached;

        var semester = await db.Semesters.AsNoTracking()
                           .Where(s => s.Id == semesterId)
                           .Select(s => new { s.StartDate, s.EndDate })
                           .FirstOrDefaultAsync(ct)
                       ?? throw new NotFoundException("Semester", semesterId);

        var periods = await db.AcademicCalendarEvents.AsNoTracking()
            .Where(e => e.SemesterId == semesterId)
            .OrderBy(e => e.StartsOn)
            .Select(e => new NonTeachingPeriod(e.StartsOn, e.EndsOn))
            .ToListAsync(ct);

        var calendar = new SemesterCalendar(
            semester.StartDate, semester.EndDate, periods,
            TeachingCalendar.GetTeachingWeeks(semester.StartDate, semester.EndDate, periods));

        cache.Set(semesterId, calendar);
        return calendar;
    }
}

/// <summary>One semester's calendar: its dates, its days off and its numbered teaching weeks.</summary>
public sealed record SemesterCalendar(
    DateOnly Start,
    DateOnly End,
    IReadOnlyList<NonTeachingPeriod> Periods,
    IReadOnlyList<TeachingWeek> Weeks);

/// <summary>Per-semester cache of <see cref="SemesterCalendar"/>. Registered as a singleton.</summary>
public sealed class AcademicCalendarCache(IMemoryCache cache)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    private static string Key(Guid semesterId) => $"academic-calendar:{semesterId}";

    public bool TryGet(Guid semesterId, out SemesterCalendar calendar) =>
        cache.TryGetValue(Key(semesterId), out calendar!);

    public void Set(Guid semesterId, SemesterCalendar calendar) =>
        cache.Set(Key(semesterId), calendar, Lifetime);

    /// <summary>Call after a semester's dates or calendar events change.</summary>
    public void Invalidate(Guid semesterId) => cache.Remove(Key(semesterId));
}
