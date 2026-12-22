using Timetable.Application.Exams;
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

/// <summary>Several rooms for one event, such as a CA exam, that needs more seats than one room has.</summary>
public sealed record RoomSetRequest
{
    /// <summary>When the rooms are needed; each room must be free for the whole of it.</summary>
    public required TimeRange Time { get; init; }

    public required int Students { get; init; }

    /// <summary>True for computer labs only, false for lecture halls only.</summary>
    public bool ComputerLabs { get; init; }

    /// <summary>The share of seats kept empty in each room, 0 to <see cref="ExamRoomChooser.MaxMarginPercent"/>.</summary>
    public int SeatMarginPercent { get; init; }

    public IReadOnlyCollection<Guid> RequiredEquipmentIds { get; init; } = [];

    /// <summary>Classes being moved, so they do not block their own rooms.</summary>
    public IReadOnlyCollection<Guid> ExcludedOccurrenceIds { get; init; } = [];

    /// <summary>Rooms not to offer.</summary>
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

    /// <summary>
    /// Chooses several rooms that together seat <see cref="RoomSetRequest.Students"/>: only rooms
    /// that are open, not under maintenance and not booked for the whole time, the fewest rooms,
    /// rooms in one building first, then the fewest empty seats.
    /// </summary>
    /// <returns>The rooms, or null when the free rooms together are too small.</returns>
    Task<ExamRoomChoice?> FindRoomsAsync(
        RoomSetRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>What hall matching needs to know about halls beyond <see cref="IResourceFacts"/>.</summary>
public interface IHallCatalog
{
    Task<IReadOnlyList<CatalogHall>> GetHallsAsync(CancellationToken cancellationToken = default);
}

public sealed record CatalogHall(Guid HallId, Guid BuildingId, string BuildingName, bool IsComputerLab);
