namespace Timetable.Application.Exams;

/// <summary>A room that is free for the whole exam.</summary>
public sealed record ExamRoomCandidate(
    Guid HallId,
    string Name,
    Guid BuildingId,
    string BuildingName,
    int Capacity);

/// <param name="UsableSeats">The seats students may use: the capacity less the seat margin.</param>
public sealed record ExamRoomPick(
    Guid HallId,
    string Name,
    Guid BuildingId,
    string BuildingName,
    int Capacity,
    int UsableSeats);

/// <summary>The rooms chosen for an exam, largest first.</summary>
public sealed record ExamRoomChoice(IReadOnlyList<ExamRoomPick> Rooms, int Students)
{
    /// <summary>Usable seats in all the rooms together.</summary>
    public int TotalSeats => Rooms.Sum(r => r.UsableSeats);

    public int SpareSeats => TotalSeats - Students;

    public bool OneBuilding => Rooms.Select(r => r.BuildingId).Distinct().Count() == 1;
}

/// <summary>
/// Owned by Member 2. Chooses the rooms for a CA exam: the fewest rooms, then rooms in one
/// building, then the fewest empty seats.
///
/// For each building on its own, and for all buildings together, it takes the largest rooms
/// until their seats cover the students, then swaps the last room for the smallest room that
/// still covers the students left over. Largest first gives the fewest rooms; the swap keeps
/// the waste small, e.g. 150 students in rooms of 60, 60, 60 and 40 get 60 + 60 + 40.
/// </summary>
public static class ExamRoomChooser
{
    /// <summary>The largest share of seats that may be kept empty between students.</summary>
    public const int MaxMarginPercent = 50;

    /// <summary>The seats left for students in a room once <paramref name="marginPercent"/> is kept empty.</summary>
    public static int UsableSeats(int capacity, int marginPercent) =>
        capacity * (100 - marginPercent) / 100;

    /// <returns>The rooms, or null when all the free rooms together are too small.</returns>
    public static ExamRoomChoice? Choose(
        IEnumerable<ExamRoomCandidate> freeRooms,
        int students,
        int marginPercent = 0)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(students, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(marginPercent, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(marginPercent, MaxMarginPercent);

        var rooms = freeRooms
            .Select(r => new ExamRoomPick(
                r.HallId, r.Name, r.BuildingId, r.BuildingName, r.Capacity,
                UsableSeats(r.Capacity, marginPercent)))
            .Where(r => r.UsableSeats > 0)
            .ToList();

        var options = rooms
            .GroupBy(r => r.BuildingId)
            .Select(building => Greedy(building.ToList(), students))
            .Append(Greedy(rooms, students))
            .OfType<List<ExamRoomPick>>()
            .ToList();

        if (options.Count == 0)
        {
            return null;
        }

        var best = options
            .OrderBy(o => o.Count)
            .ThenBy(o => o.Select(r => r.BuildingId).Distinct().Count())
            .ThenBy(o => o.Sum(r => r.UsableSeats))
            .ThenBy(o => string.Join("|", o.Select(r => r.Name)), StringComparer.OrdinalIgnoreCase)
            .First();

        return new ExamRoomChoice(
            best.OrderByDescending(r => r.UsableSeats)
                .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            students);
    }

    /// <summary>Largest rooms first until the students fit, then the smallest possible last room.</summary>
    private static List<ExamRoomPick>? Greedy(List<ExamRoomPick> rooms, int students)
    {
        var byLargest = rooms
            .OrderByDescending(r => r.UsableSeats)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var chosen = new List<ExamRoomPick>();
        var seats = 0;

        foreach (var room in byLargest)
        {
            if (seats >= students)
            {
                break;
            }

            chosen.Add(room);
            seats += room.UsableSeats;
        }

        if (seats < students)
        {
            return null;
        }

        var last = chosen[^1];
        chosen.RemoveAt(chosen.Count - 1);
        var left = students - chosen.Sum(r => r.UsableSeats);
        var buildings = chosen.Select(r => r.BuildingId).ToHashSet();

        // The last room itself still qualifies, so a replacement always exists.
        var smallest = byLargest
            .Where(r => !chosen.Contains(r) && r.UsableSeats >= left)
            .OrderBy(r => r.UsableSeats)
            .ThenByDescending(r => buildings.Count == 0 || buildings.Contains(r.BuildingId))
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault() ?? last;

        chosen.Add(smallest);
        return chosen;
    }
}
