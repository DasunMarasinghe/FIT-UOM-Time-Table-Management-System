namespace Timetable.Application.Halls;

/// <summary>
/// Owned by Member 4 (lecturer names come from Member 2's data). Supplies what the clash
/// checker needs to know about halls and lecturers.
/// </summary>
public interface IResourceFacts
{
    /// <summary>
    /// Returns an entry for every requested hall and lecturer. Maintenance periods only need
    /// to cover the window between <paramref name="from"/> and <paramref name="to"/>.
    /// </summary>
    Task<ResourceFacts> GetAsync(
        IReadOnlySet<Guid> hallIds,
        IReadOnlySet<Guid> lecturerIds,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default);
}

public sealed record ResourceFacts(
    IReadOnlyDictionary<Guid, HallFacts> Halls,
    IReadOnlyDictionary<Guid, LecturerFacts> Lecturers);

/// <param name="EquipmentIds">Only equipment in working condition.</param>
public sealed record HallFacts(
    string Name,
    int Capacity,
    IReadOnlySet<Guid> EquipmentIds,
    IReadOnlyList<AvailabilityWindow> Availability,
    IReadOnlyList<MaintenancePeriod> Maintenance);

public sealed record LecturerFacts(
    string Name,
    IReadOnlyList<AvailabilityWindow> Availability);

/// <summary>A weekly window in Sri Lanka time. A null effective date means no limit.</summary>
public sealed record AvailabilityWindow(
    DayOfWeek Day,
    TimeOnly Start,
    TimeOnly End,
    bool Available,
    DateOnly? EffectiveFrom = null,
    DateOnly? EffectiveTo = null);

public sealed record MaintenancePeriod(
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string Reason);
