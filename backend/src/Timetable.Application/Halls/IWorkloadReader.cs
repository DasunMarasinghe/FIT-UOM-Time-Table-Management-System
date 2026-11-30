namespace Timetable.Application.Halls;

/// <summary>Owned by Member 4's workload engine.</summary>
public interface IWorkloadReader
{
    /// <summary>
    /// Returns one entry for every combination of the given lecturers and weeks, including
    /// weeks with nothing booked. Cancelled and excluded classes are not counted.
    /// </summary>
    /// <param name="weekStarts">Mondays.</param>
    Task<IReadOnlyList<LecturerWeekLoad>> GetWeeklyLoadsAsync(
        IReadOnlySet<Guid> lecturerIds,
        IReadOnlySet<DateOnly> weekStarts,
        IReadOnlySet<Guid> excludedOccurrenceIds,
        CancellationToken cancellationToken = default);
}

public sealed record LecturerWeekLoad(
    Guid LecturerId,
    DateOnly WeekStart,
    TimeSpan Booked,
    TimeSpan Maximum);
