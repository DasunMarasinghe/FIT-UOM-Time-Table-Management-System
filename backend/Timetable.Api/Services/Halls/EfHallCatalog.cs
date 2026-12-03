using Microsoft.EntityFrameworkCore;
using Timetable.Api.Data;
using Timetable.Api.Domain.Halls;
using Timetable.Application.Halls.Matching;

namespace Timetable.Api.Services.Halls;

/// <summary>Loads every hall's building and type for hall matching.</summary>
public sealed class EfHallCatalog(ApplicationDbContext db) : IHallCatalog
{
    public async Task<IReadOnlyList<CatalogHall>> GetHallsAsync(CancellationToken cancellationToken = default) =>
        await db.Halls.AsNoTracking()
            .Select(h => new CatalogHall(h.Id, h.BuildingId, h.Building.Name, h.HallType == HallType.ComputerLab))
            .ToListAsync(cancellationToken);
}
