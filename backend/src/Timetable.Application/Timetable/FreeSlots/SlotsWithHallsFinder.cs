using Timetable.Application.Halls;
using Timetable.Application.Halls.Matching;
using Timetable.Domain.Timetable;

namespace Timetable.Application.Timetable.FreeSlots;

/// <param name="SpareSeats">Seats left over; negative when a chosen hall is too small.</param>
public sealed record SlotWithHall(FreeSlot Slot, Guid HallId, string HallName, int SpareSeats);

/// <summary>
/// Free slots where a suitable hall is free too. Takes <see cref="FreeSlotFinder"/>'s slots in
/// score order and gives each the best-fit hall (Member 4's <see cref="IHallMatcher"/>) that is
/// free on every date of the slot; slots with no such hall are left out. When the request names
/// a hall, the finder has already removed its busy times, so that hall is simply reported.
/// </summary>
public sealed class SlotsWithHallsFinder(
    FreeSlotFinder slots,
    IHallMatcher halls,
    IResourceFacts resourceFacts)
{
    /// <summary>Slots looked at per wanted result, so full halls do not empty the answer.</summary>
    private const int Oversearch = 4;

    private const int MostSlotsToTry = 100;

    public async Task<IReadOnlyList<SlotWithHall>> FindAsync(
        FreeSlotRequest request,
        int students,
        CancellationToken cancellationToken = default)
    {
        if (request.HallId is { } chosen)
        {
            return await InChosenHallAsync(request, chosen, students, cancellationToken);
        }

        var candidates = await slots.FindAsync(
            request with { Limit = Math.Min(request.Limit * Oversearch, MostSlotsToTry) },
            cancellationToken);

        var found = new List<SlotWithHall>();

        foreach (var slot in candidates)
        {
            if (found.Count == request.Limit)
            {
                break;
            }

            var matches = await halls.FindAsync(
                new HallMatchRequest
                {
                    Times = slot.Dates
                        .Select(d => new TimeRange(
                            SriLankaTime.ToUtc(d, slot.Start), SriLankaTime.ToUtc(d, slot.End)))
                        .ToList(),
                    Students = students,
                    SessionType = request.SessionType,
                    RequiredEquipmentIds = request.RequiredEquipmentIds,
                    BatchId = request.BatchId,
                    ExcludedOccurrenceIds = request.ExcludedOccurrenceIds
                },
                cancellationToken);

            if (matches.Count > 0)
            {
                var best = matches[0];
                found.Add(new SlotWithHall(slot, best.HallId, best.Name, best.SpareSeats));
            }
        }

        return found;
    }

    private async Task<IReadOnlyList<SlotWithHall>> InChosenHallAsync(
        FreeSlotRequest request, Guid hallId, int students, CancellationToken cancellationToken)
    {
        var found = await slots.FindAsync(request, cancellationToken);

        if (found.Count == 0)
        {
            return [];
        }

        var facts = await resourceFacts.GetAsync(
            new HashSet<Guid> { hallId },
            new HashSet<Guid>(),
            SriLankaTime.ToUtc(found.Min(s => s.FirstDate), TimeOnly.MinValue),
            SriLankaTime.ToUtc(found.Max(s => s.FirstDate).AddDays(1), TimeOnly.MinValue),
            cancellationToken);

        var hall = facts.Halls[hallId];

        // The chosen hall lacks equipment the class needs: no time in it will do.
        if (!request.RequiredEquipmentIds.All(hall.EquipmentIds.Contains))
        {
            return [];
        }

        return found
            .Select(s => new SlotWithHall(s, hallId, hall.Name, hall.Capacity - students))
            .ToList();
    }
}
