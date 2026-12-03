using Timetable.Domain.Timetable;

namespace Timetable.Application.Timetable.Clashes;

/// <summary>What the conflict rules need to know about one class.</summary>
public sealed record TimetableSlot(
    Guid HallId,
    Guid LecturerId,
    Guid BatchId,
    int? GroupNumber,
    bool IsOnline,
    TimeRange Time);

/// <param name="Overlaps">True for a time overlap; false when the only problem is a missing gap.</param>
/// <param name="Resources">The hall, lecturer or batch the two classes share. Never empty.</param>
public sealed record SlotConflict(bool Overlaps, IReadOnlyList<SharedResource> Resources);

/// <summary>
/// The rule for "do two classes conflict?", shared by the clash checker and the free slot
/// finder. Two classes conflict only if they share a hall, lecturer or batch, and either
/// overlap or are too close together (see <see cref="TeachingDayRules.LacksRequiredGap"/>).
/// </summary>
public static class ClassConflictRules
{
    /// <returns>The conflict, or null when the two classes can both be held.</returns>
    public static SlotConflict? Find(TimetableSlot a, TimetableSlot b)
    {
        var overlaps = a.Time.Overlaps(b.Time);
        var eitherOnline = a.IsOnline || b.IsOnline;

        var lacksGap =
            TeachingDayRules.LacksRequiredGap(a.Time, b.Time, eitherOnline) ||
            TeachingDayRules.LacksRequiredGap(b.Time, a.Time, eitherOnline);

        if (!overlaps && !lacksGap)
        {
            return null;
        }

        var shared = SharedResources(a, b).ToList();

        return shared.Count == 0 ? null : new SlotConflict(overlaps, shared);
    }

    public static IEnumerable<SharedResource> SharedResources(TimetableSlot a, TimetableSlot b)
    {
        if (a.HallId == b.HallId)
        {
            yield return SharedResource.Hall;
        }

        if (a.LecturerId == b.LecturerId)
        {
            yield return SharedResource.Lecturer;
        }

        // Different groups of one batch can meet at the same time; a whole-batch class
        // (no group) involves every group.
        if (a.BatchId == b.BatchId &&
            (a.GroupNumber is null || b.GroupNumber is null || a.GroupNumber == b.GroupNumber))
        {
            yield return SharedResource.Batch;
        }
    }
}
