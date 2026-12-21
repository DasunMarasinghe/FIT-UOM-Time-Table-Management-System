namespace Timetable.Application.Exams;

/// <summary>A student of the batch. <paramref name="IndexNumber"/> is null when none has been entered.</summary>
public sealed record ExamStudent(string StudentId, string Name, string? IndexNumber);

/// <summary>A room to seat students in, in the order the rooms are filled.</summary>
/// <param name="UsableSeats">The seats to fill first: the capacity less the seat margin.</param>
public sealed record SeatingRoom(Guid HallId, int Capacity, int UsableSeats);

/// <summary>The students seated in one room: a continuous range of index numbers.</summary>
public sealed record SeatedRoom(
    Guid HallId,
    int Capacity,
    string FirstIndex,
    string LastIndex,
    IReadOnlyList<ExamStudent> Students)
{
    public int StudentCount => Students.Count;
}

/// <param name="Rooms">Only rooms that got students, in the order they were filled.</param>
/// <param name="Unseated">Students with no index number; they are not seated and must be reported.</param>
public sealed record SeatingPlan(IReadOnlyList<SeatedRoom> Rooms, IReadOnlyList<ExamStudent> Unseated);

/// <summary>
/// Owned by Member 2. Seats a batch in its exam rooms by index number: the students are
/// sorted by index number and fill the first room up to its usable seats, then the next, so
/// each room gets a continuous range such as 244001A–244060K. If the usable seats run out,
/// the few students left go into the spare seats (the seat margin) of the last room, then of
/// the room before it, rather than needing another room.
/// </summary>
public static class ExamSeating
{
    /// <exception cref="InvalidOperationException">
    /// The rooms cannot seat every student with an index number even using their spare seats.
    /// </exception>
    public static SeatingPlan Seat(IEnumerable<ExamStudent> students, IReadOnlyList<SeatingRoom> rooms)
    {
        var all = students.ToList();

        var unseated = all
            .Where(s => string.IsNullOrWhiteSpace(s.IndexNumber))
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Index numbers have a fixed format (e.g. 244001A), so ordinal order is index order.
        var ordered = all
            .Where(s => !string.IsNullOrWhiteSpace(s.IndexNumber))
            .Select(s => s with { IndexNumber = s.IndexNumber!.Trim().ToUpperInvariant() })
            .OrderBy(s => s.IndexNumber, StringComparer.Ordinal)
            .ThenBy(s => s.StudentId, StringComparer.Ordinal)
            .ToList();

        var capacity = rooms.Sum(r => r.Capacity);

        if (ordered.Count > capacity)
        {
            throw new InvalidOperationException(
                $"The rooms seat {capacity} students, but {ordered.Count} need a seat.");
        }

        var sizes = RoomSizes(rooms, ordered.Count);
        var seated = new List<SeatedRoom>();
        var next = 0;

        for (var i = 0; i < rooms.Count; i++)
        {
            if (sizes[i] == 0)
            {
                continue;
            }

            var group = ordered.GetRange(next, sizes[i]);
            next += sizes[i];
            seated.Add(new SeatedRoom(
                rooms[i].HallId, rooms[i].Capacity, group[0].IndexNumber!, group[^1].IndexNumber!, group));
        }

        return new SeatingPlan(seated, unseated);
    }

    /// <summary>How many students each room takes, in room order.</summary>
    private static int[] RoomSizes(IReadOnlyList<SeatingRoom> rooms, int students)
    {
        var usable = rooms.Select(r => Math.Clamp(r.UsableSeats, 0, r.Capacity)).ToArray();
        var sizes = new int[rooms.Count];
        var left = students;

        for (var i = 0; i < rooms.Count && left > 0; i++)
        {
            sizes[i] = Math.Min(usable[i], left);
            left -= sizes[i];
        }

        // Only when every usable seat is taken: spare seats, last room first.
        for (var i = rooms.Count - 1; i >= 0 && left > 0; i--)
        {
            var spare = Math.Min(rooms[i].Capacity - usable[i], left);
            sizes[i] += spare;
            left -= spare;
        }

        return sizes;
    }
}
