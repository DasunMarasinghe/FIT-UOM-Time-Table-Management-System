using Timetable.Domain.Timetable;

namespace Timetable.Application.Timetable.Generation;

/// <summary>The changes to save after a session is edited.</summary>
public sealed record RegenerationPlan(
    IReadOnlyList<Occurrence> ToAdd,
    IReadOnlyList<Occurrence> ToUpdate,
    IReadOnlyList<Occurrence> ToRemove);

/// <summary>
/// Compares a session's saved classes with freshly generated ones. A session has at most one
/// class a week, so classes are matched by week.
/// </summary>
public static class RegenerationPlanner
{
    /// <param name="existing">The session's saved classes.</param>
    /// <param name="fresh">The classes generated from the edited session.</param>
    /// <param name="changed">
    /// Classes that were changed individually, mapped to the date they were originally on.
    /// </param>
    /// <param name="now">Classes that have started by this time are history.</param>
    public static RegenerationPlan Plan(
        IReadOnlyCollection<Occurrence> existing,
        IReadOnlyCollection<Occurrence> fresh,
        IReadOnlyDictionary<Guid, DateOnly> changed,
        DateTimeOffset now)
    {
        var protectedClasses = existing
            .Where(o => o.StartsAt <= now ||
                        o.Status != OccurrenceStatus.Scheduled ||
                        changed.ContainsKey(o.Id))
            .ToHashSet();

        // A protected class still counts as its original week's class.
        var takenWeeks = protectedClasses
            .Select(o => SriLankaTime.WeekStart(changed.GetValueOrDefault(o.Id, o.Date)))
            .ToHashSet();

        var unmatched = fresh
            .Where(o => !takenWeeks.Contains(SriLankaTime.WeekStart(o.Date)))
            .ToDictionary(o => SriLankaTime.WeekStart(o.Date));

        var toUpdate = new List<Occurrence>();
        var toRemove = new List<Occurrence>();

        foreach (var current in existing.Where(o => !protectedClasses.Contains(o)))
        {
            if (!unmatched.Remove(SriLankaTime.WeekStart(current.Date), out var replacement))
            {
                toRemove.Add(current);
                continue;
            }

            // If the new day has already passed this week, the saved class stays as it is.
            if (replacement.StartsAt <= now)
            {
                continue;
            }

            // The id is kept so that calendar feeds update the class instead of duplicating it.
            var updated = replacement with { Id = current.Id };

            if (updated != current)
            {
                toUpdate.Add(updated);
            }
        }

        var toAdd = unmatched.Values
            .Where(o => o.StartsAt > now)
            .OrderBy(o => o.StartsAt)
            .ToList();

        return new RegenerationPlan(toAdd, toUpdate, toRemove);
    }
}
