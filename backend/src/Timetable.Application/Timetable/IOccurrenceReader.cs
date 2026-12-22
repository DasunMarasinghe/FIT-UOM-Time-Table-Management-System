using Timetable.Domain.Timetable;

namespace Timetable.Application.Timetable;

public interface IOccurrenceReader
{
    /// <summary>
    /// In a single database query, returns every class that is not cancelled or excluded,
    /// starts before <see cref="ScheduledClassQuery.To"/>, ends after
    /// <see cref="ScheduledClassQuery.From"/>, and uses one of the halls, lecturers or batches.
    /// </summary>
    Task<IReadOnlyList<ScheduledClass>> GetScheduledAsync(
        ScheduledClassQuery query,
        CancellationToken cancellationToken = default);
}

public sealed record ScheduledClassQuery(
    DateTimeOffset From,
    DateTimeOffset To,
    IReadOnlySet<Guid> HallIds,
    IReadOnlySet<Guid> LecturerIds,
    IReadOnlySet<Guid> BatchIds,
    IReadOnlySet<Guid> ExcludedOccurrenceIds);

/// <summary>A saved class, with the subject code used in clash messages.</summary>
public sealed record ScheduledClass(
    Guid OccurrenceId,
    string SubjectCode,
    Guid HallId,
    Guid LecturerId,
    Guid BatchId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    OccurrenceStatus Status = OccurrenceStatus.Scheduled,
    int? GroupNumber = null,
    bool IsOnline = false,
    Guid? ExamBookingId = null);
