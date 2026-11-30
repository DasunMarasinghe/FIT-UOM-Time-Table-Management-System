using Timetable.Domain.Timetable;

namespace Timetable.Application.Academic;

/// <summary>
/// Owned by Member 2. Only the method the timetable module calls is declared here.
/// </summary>
public interface IAcademicCalendar
{
    /// <summary>
    /// The dates on which a weekly slot falls in a semester, with holidays, exam weeks and
    /// study weeks already removed and the recurrence already applied.
    /// </summary>
    /// <param name="onceDate">Required when <paramref name="recurrence"/> is Once.</param>
    Task<IReadOnlyList<DateOnly>> GetClassDatesAsync(
        Guid semesterId,
        DayOfWeek day,
        Recurrence recurrence,
        DateOnly? onceDate = null,
        CancellationToken cancellationToken = default);
}
