using Timetable.Application.Halls;
using Timetable.Domain.Timetable;

namespace Timetable.Application.Reports;

/// <summary>A stretch of one day, in Sri Lanka time.</summary>
public readonly record struct DayBlock(TimeOnly Start, TimeOnly End);

/// <summary>
/// The arithmetic behind the hall utilisation report (Member 5): booked time divided by open
/// time. A hall open 50 hours with 30 hours booked is 60% used.
/// </summary>
public static class HallUsage
{
    /// <summary>
    /// When a hall can be used on one date: the teaching day without lunch and the Union Hour,
    /// inside its opening windows (a day with none is open), without closed windows and
    /// maintenance. Empty at weekends.
    /// </summary>
    public static IReadOnlyList<DayBlock> OpenBlocks(
        DateOnly date,
        IReadOnlyList<AvailabilityWindow> windows,
        IReadOnlyList<MaintenancePeriod> maintenance)
    {
        if (!TeachingDayRules.IsTeachingDay(date.DayOfWeek))
        {
            return [];
        }

        var teachingDay = new TimeRange(
            SriLankaTime.ToUtc(date, TeachingDayRules.DayStart),
            SriLankaTime.ToUtc(date, TeachingDayRules.DayEnd));
        var today = OpeningHours.WindowsOn(teachingDay, windows).ToList();

        IReadOnlyList<DayBlock> open = [new(TeachingDayRules.DayStart, TeachingDayRules.DayEnd)];

        var opening = today.Where(w => w.Available).Select(w => new DayBlock(w.Start, w.End)).ToList();
        if (opening.Count > 0)
        {
            open = Intersect(open, Merge(opening));
        }

        var closed = today.Where(w => !w.Available).Select(w => new DayBlock(w.Start, w.End))
            .Append(new DayBlock(TeachingDayRules.LunchStart, TeachingDayRules.LunchEnd))
            .ToList();
        if (date.DayOfWeek == TeachingDayRules.UnionHourDay)
        {
            closed.Add(new DayBlock(TeachingDayRules.UnionHourStart, TeachingDayRules.UnionHourEnd));
        }

        foreach (var period in maintenance)
        {
            var from = SriLankaTime.ToLocal(period.StartsAt);
            var to = SriLankaTime.ToLocal(period.EndsAt);
            var firstDay = DateOnly.FromDateTime(from);
            var lastDay = DateOnly.FromDateTime(to);
            if (date < firstDay || date > lastDay)
            {
                continue;
            }

            closed.Add(new DayBlock(
                date == firstDay ? TimeOnly.FromDateTime(from) : TimeOnly.MinValue,
                date == lastDay ? TimeOnly.FromDateTime(to) : TimeOnly.MaxValue));
        }

        return Subtract(open, Merge(closed));
    }

    /// <summary>Sorted by start, with overlapping and touching blocks joined and empty ones dropped.</summary>
    public static IReadOnlyList<DayBlock> Merge(IEnumerable<DayBlock> blocks)
    {
        var merged = new List<DayBlock>();
        foreach (var block in blocks.Where(b => b.Start < b.End).OrderBy(b => b.Start))
        {
            if (merged.Count > 0 && block.Start <= merged[^1].End)
            {
                if (block.End > merged[^1].End)
                {
                    merged[^1] = merged[^1] with { End = block.End };
                }
            }
            else
            {
                merged.Add(block);
            }
        }

        return merged;
    }

    /// <summary>The time both lists cover. Both must already be merged.</summary>
    public static IReadOnlyList<DayBlock> Intersect(IReadOnlyList<DayBlock> a, IReadOnlyList<DayBlock> b) =>
        (from x in a
         from y in b
         let start = x.Start > y.Start ? x.Start : y.Start
         let end = x.End < y.End ? x.End : y.End
         where start < end
         orderby start
         select new DayBlock(start, end)).ToList();

    public static TimeSpan Length(IEnumerable<DayBlock> blocks) =>
        TimeSpan.FromTicks(blocks.Sum(b => (b.End - b.Start).Ticks));

    /// <returns>Null when there was no open time to use.</returns>
    public static int? Percent(TimeSpan booked, TimeSpan open) =>
        open <= TimeSpan.Zero
            ? null
            : (int)Math.Round(booked / open * 100, MidpointRounding.AwayFromZero);

    private static IReadOnlyList<DayBlock> Subtract(IReadOnlyList<DayBlock> from, IReadOnlyList<DayBlock> remove)
    {
        var left = new List<DayBlock>();
        foreach (var block in from)
        {
            var start = block.Start;
            foreach (var cut in remove.Where(r => r.Start < block.End && block.Start < r.End))
            {
                if (cut.Start > start)
                {
                    left.Add(new DayBlock(start, cut.Start));
                }

                if (cut.End > start)
                {
                    start = cut.End;
                }
            }

            if (start < block.End)
            {
                left.Add(new DayBlock(start, block.End));
            }
        }

        return left;
    }
}
