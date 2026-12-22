namespace Timetable.Application.Timetable.Clashes;

/// <summary>A class someone wants to save.</summary>
public sealed record ProposedClass
{
    public required string SubjectCode { get; init; }

    public required Guid HallId { get; init; }

    public required Guid LecturerId { get; init; }

    public required Guid BatchId { get; init; }

    public required DateTimeOffset StartsAt { get; init; }

    public required DateTimeOffset EndsAt { get; init; }

    public int ExpectedStudents { get; init; }

    public IReadOnlyCollection<Guid> RequiredEquipmentIds { get; init; } = [];

    /// <summary>The lab or tutorial group (1 = G1). Null means the whole batch.</summary>
    public int? GroupNumber { get; init; }

    /// <summary>Online classes need no gap before or after them.</summary>
    public bool IsOnline { get; init; }

    /// <summary>Set when an existing class is being changed, so it cannot clash with itself.</summary>
    public Guid? OccurrenceId { get; init; }

    /// <summary>
    /// Set on the rooms of a CA exam. Rooms of the same exam share the lecturer and the batch
    /// at the same time, so they never clash with each other on those two; a hall clash still counts.
    /// </summary>
    public Guid? ExamBookingId { get; init; }
}

/// <param name="ReplacedOccurrenceIds">Saved classes that the proposed ones will replace.</param>
public sealed record ClashCheckRequest(
    IReadOnlyList<ProposedClass> Classes,
    IReadOnlyCollection<Guid>? ReplacedOccurrenceIds = null);

/// <summary>A problem that blocks the save.</summary>
public enum HardClashType
{
    Hall,
    Lecturer,
    Batch,
    GapRequired,
    OutsideTeachingHours,
    LunchInterval,
    UnionHour
}

/// <summary>What two classes have in common.</summary>
public enum SharedResource
{
    Hall,
    Lecturer,
    Batch
}

/// <param name="Resource">Set when the clash is with another class.</param>
/// <param name="OtherOccurrenceId">
/// The saved class clashed with. Null when the other class is also only proposed.
/// </param>
public sealed record HardClash(
    HardClashType Type,
    ProposedClass Proposed,
    string Message,
    SharedResource? Resource = null,
    Guid? OtherOccurrenceId = null)
{
    /// <summary>The error code the API returns.</summary>
    public string Code => Type switch
    {
        HardClashType.Hall => "HALL_CLASH",
        HardClashType.Lecturer => "LECTURER_CLASH",
        HardClashType.Batch => "BATCH_CLASH",
        HardClashType.GapRequired => "GAP_REQUIRED",
        HardClashType.OutsideTeachingHours => "OUTSIDE_TEACHING_HOURS",
        HardClashType.LunchInterval => "LUNCH_INTERVAL",
        HardClashType.UnionHour => "UNION_HOUR",
        _ => throw new InvalidOperationException($"No error code for {Type}.")
    };
}

public enum ClashWarningType
{
    HallTooSmall,
    MissingEquipment,
    HallClosed,
    Maintenance,
    LecturerUnavailable,
    OverWeeklyHours
}

/// <summary>A problem the coordinator may override.</summary>
public sealed record ClashWarning(
    ClashWarningType Type,
    ProposedClass Proposed,
    string Message);

public sealed record ClashResult(
    IReadOnlyList<HardClash> HardClashes,
    IReadOnlyList<ClashWarning> Warnings)
{
    public bool HasHardClashes => HardClashes.Count > 0;
}
