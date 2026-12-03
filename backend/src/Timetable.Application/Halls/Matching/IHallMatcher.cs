using Timetable.Domain.Timetable;

namespace Timetable.Application.Halls.Matching;

public sealed record HallMatchRequest
{
    /// <summary>When the hall is needed; it must be free for every one of these.</summary>
    public required IReadOnlyList<TimeRange> Times { get; init; }

    public required int Students { get; init; }

    /// <summary>Labs go to computer labs; other classes to lecture halls when one fits.</summary>
    public SessionType SessionType { get; init; } = SessionType.Lecture;

    public IReadOnlyCollection<Guid> RequiredEquipmentIds { get; init; } = [];

    /// <summary>When set, halls in the building of the batch's previous class that day come first.</summary>
    public Guid? BatchId { get; init; }

    /// <summary>Classes being moved, so they do not block their own new hall.</summary>
    public IReadOnlyCollection<Guid> ExcludedOccurrenceIds { get; init; } = [];

    /// <summary>Halls not to offer, for example ones already given to another class.</summary>
    public IReadOnlyCollection<Guid> ExcludedHallIds { get; init; } = [];
}

/// <param name="BookingsThatDay">Classes already in the hall on the requested date or dates.</param>
public sealed record HallMatch(
    Guid HallId,
    string Name,
    Guid BuildingId,
    string BuildingName,
    bool IsComputerLab,
    int Capacity,
    int SpareSeats,
    bool SameBuildingAsPreviousClass,
    int BookingsThatDay);

/// <summary>
/// Owned by Member 4. Finds halls for a class, best first: used by the free slot finder,
/// clash fixes, relocation and request approval.
/// </summary>
public interface IHallMatcher
{
    Task<IReadOnlyList<HallMatch>> FindAsync(
        HallMatchRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>What hall matching needs to know about halls beyond <see cref="IResourceFacts"/>.</summary>
public interface IHallCatalog
{
    Task<IReadOnlyList<CatalogHall>> GetHallsAsync(CancellationToken cancellationToken = default);
}

public sealed record CatalogHall(Guid HallId, Guid BuildingId, string BuildingName, bool IsComputerLab);
