using Timetable.Application.Halls;
using Timetable.Application.Halls.Matching;
using Timetable.Application.Timetable;

namespace Timetable.UnitTests.Halls;

/// <summary>The halls and classes of one test.</summary>
internal sealed class FakeHallWorld : IHallCatalog, IResourceFacts, IOccurrenceReader
{
    private static readonly Guid DefaultBuilding = Guid.NewGuid();

    private readonly List<CatalogHall> _halls = [];
    private readonly Dictionary<Guid, HallFacts> _facts = [];
    public List<ScheduledClass> Classes { get; } = [];

    public Guid Add(
        string name, int capacity, bool lab = false, Guid? building = null, Guid[]? equipment = null,
        AvailabilityWindow[]? open = null, MaintenancePeriod[]? maintenance = null)
    {
        var id = Guid.NewGuid();
        _halls.Add(new CatalogHall(id, building ?? DefaultBuilding, "Building", lab));
        _facts[id] = new HallFacts(
            name, capacity, (equipment ?? []).ToHashSet(), open ?? [], maintenance ?? []);
        return id;
    }

    public Task<IReadOnlyList<CatalogHall>> GetHallsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CatalogHall>>(_halls);

    public Task<ResourceFacts> GetAsync(
        IReadOnlySet<Guid> hallIds, IReadOnlySet<Guid> lecturerIds,
        DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ResourceFacts(_facts, new Dictionary<Guid, LecturerFacts>()));

    public Task<IReadOnlyList<ScheduledClass>> GetScheduledAsync(
        ScheduledClassQuery query, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ScheduledClass>>(Classes
            .Where(c => c.StartsAt < query.To && c.EndsAt > query.From)
            .ToList());
}
