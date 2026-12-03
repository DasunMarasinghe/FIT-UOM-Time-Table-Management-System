using Microsoft.EntityFrameworkCore;
using Timetable.Api.Data;
using Timetable.Api.Domain.Halls;
using Timetable.Application.Halls;

namespace Timetable.Api.Services.Halls;

/// <summary>
/// Gives the clash checker the real facts about halls and lecturers: hall names and sizes,
/// working equipment, opening hours, maintenance, and when lecturers cannot teach.
/// </summary>
public sealed class HallResourceFacts(ApplicationDbContext db) : IResourceFacts
{
    public async Task<ResourceFacts> GetAsync(
        IReadOnlySet<Guid> hallIds,
        IReadOnlySet<Guid> lecturerIds,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default) =>
        new(await GetHallsAsync(hallIds, from, to, cancellationToken),
            await GetLecturersAsync(lecturerIds, cancellationToken));

    private async Task<IReadOnlyDictionary<Guid, HallFacts>> GetHallsAsync(
        IReadOnlySet<Guid> hallIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var ids = hallIds.ToList();
        var fromUtc = from.ToUniversalTime(); // timestamptz columns take UTC only
        var toUtc = to.ToUniversalTime();

        var halls = await db.Halls.AsNoTracking()
            .Where(h => ids.Contains(h.Id))
            .Select(h => new
            {
                h.Id,
                h.Name,
                h.Capacity,
                Equipment = h.Equipment
                    .Where(e => e.Condition == EquipmentCondition.Working)
                    .Select(e => e.EquipmentId)
                    .ToList(),
                Availability = h.Availability
                    .Select(a => new { a.DayOfWeek, a.StartTime, a.EndTime, a.Available, a.EffectiveFrom, a.EffectiveTo })
                    .ToList(),
                Maintenance = h.Maintenance
                    .Where(m => m.StartsAt < toUtc && m.EndsAt > fromUtc)
                    .Select(m => new { m.StartsAt, m.EndsAt, m.Reason })
                    .ToList()
            })
            .AsSplitQuery()
            .ToListAsync(ct);

        var facts = halls.ToDictionary(
            h => h.Id,
            h => new HallFacts(
                h.Name,
                h.Capacity,
                h.Equipment.ToHashSet(),
                h.Availability
                    .Select(a => new AvailabilityWindow(
                        a.DayOfWeek, a.StartTime, a.EndTime, a.Available, a.EffectiveFrom, a.EffectiveTo))
                    .ToList(),
                h.Maintenance
                    .OrderBy(m => m.StartsAt)
                    .Select(m => new MaintenancePeriod(m.StartsAt, m.EndsAt, m.Reason))
                    .ToList()));

        // Sessions do not yet have to point at a real hall, so an unknown id gets a stand-in
        // with no limits.
        // TODO(Member 3): once sessions.hall_id is a foreign key to halls, remove this.
        foreach (var id in ids.Where(id => !facts.ContainsKey(id)))
        {
            facts[id] = new HallFacts($"Hall {id.ToString()[..8]}", int.MaxValue, new HashSet<Guid>(), [], []);
        }

        return facts;
    }

    private async Task<IReadOnlyDictionary<Guid, LecturerFacts>> GetLecturersAsync(
        IReadOnlySet<Guid> lecturerIds, CancellationToken ct)
    {
        var ids = lecturerIds.ToList();

        var names = await db.Lecturers.AsNoTracking()
            .Where(l => ids.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, l => (l.Title + " " + l.FullName).Trim(), ct);

        var windows = (await db.LecturerAvailability.AsNoTracking()
                .Where(a => ids.Contains(a.LecturerId))
                .ToListAsync(ct))
            .ToLookup(a => a.LecturerId);

        return ids.ToDictionary(
            id => id,
            id => new LecturerFacts(
                names.GetValueOrDefault(id, "The lecturer"),
                windows[id]
                    .Select(a => new AvailabilityWindow(a.DayOfWeek, a.StartTime, a.EndTime, a.Available))
                    .ToList()));
    }
}
