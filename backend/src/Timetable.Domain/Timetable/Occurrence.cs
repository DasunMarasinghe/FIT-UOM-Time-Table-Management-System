namespace Timetable.Domain.Timetable;

/// <summary>One dated class generated from a <see cref="Session"/>.</summary>
public sealed record Occurrence
{
    public required Guid Id { get; init; }

    public required Guid SessionId { get; init; }

    /// <summary>The class date in Sri Lanka.</summary>
    public required DateOnly Date { get; init; }

    public required DateTimeOffset StartsAt { get; init; }

    public required DateTimeOffset EndsAt { get; init; }

    public required Guid HallId { get; init; }

    public required Guid LecturerId { get; init; }

    public required Guid BatchId { get; init; }

    public OccurrenceStatus Status { get; init; } = OccurrenceStatus.Scheduled;
}
