using Timetable.Application.Halls.Matching;
using Timetable.Application.Timetable.Clashes;
using Timetable.Application.Timetable.FreeSlots;
using Timetable.Domain.Timetable;

namespace Timetable.Application.Timetable.Problems;

/// <summary>The kinds of fix, from the smallest change to the largest.</summary>
public enum FixKind
{
    /// <summary>Same time, another hall.</summary>
    OtherHall,

    /// <summary>Another time on the same day.</summary>
    OtherTimeSameDay,

    /// <summary>Another day.</summary>
    OtherDay,

    /// <summary>Move just one class (one date).</summary>
    OneClass
}

/// <summary>The session a problem belongs to, as the fix planner needs it.</summary>
public sealed record ProblemSession
{
    public required Guid SessionId { get; init; }
    public required Guid SemesterId { get; init; }
    public required Guid BatchId { get; init; }
    public required Guid LecturerId { get; init; }
    public required Guid HallId { get; init; }
    public int? GroupNumber { get; init; }
    public bool IsOnline { get; init; }
    public required SessionType SessionType { get; init; }
    public required Recurrence Recurrence { get; init; }
    public required DayOfWeek Day { get; init; }
    public required TimeOnly Start { get; init; }
    public required TimeOnly End { get; init; }
    public DateOnly? OnceDate { get; init; }
    public required int Students { get; init; }
    public required string SubjectCode { get; init; }

    /// <summary>The session's live future classes.</summary>
    public required IReadOnlyList<ScannedClass> FutureClasses { get; init; }
}

/// <param name="Date">For <see cref="FixKind.OneClass"/>: the class's new date.</param>
/// <param name="OccurrenceId">For <see cref="FixKind.OneClass"/>: the class to move.</param>
/// <param name="ApplyNow">
/// True when the fix changes the whole session, so it can be applied with PUT /sessions/{id}.
/// One-class moves wait for Member 5's change handling.
/// </param>
public sealed record ClashFix(
    int Rank,
    FixKind Kind,
    string Description,
    Guid HallId,
    string HallName,
    DayOfWeek Day,
    TimeOnly Start,
    TimeOnly End,
    DateOnly? Date,
    Guid? OccurrenceId,
    bool ApplyNow,
    IReadOnlyList<string> Reasons);

/// <param name="Note">Why there are no fixes, or what else to try.</param>
public sealed record FixPlan(IReadOnlyList<ClashFix> Fixes, string? Note);

/// <summary>
/// Ranked fixes for a timetable problem: the smallest change first. A problem on every date of
/// a session is fixed by moving the whole session (another hall, then another time that day,
/// then another day). A problem on some dates only is fixed one class at a time. Every fix is
/// checked with the clash checker before it is offered.
/// </summary>
public sealed class ClashFixPlanner(IHallMatcher halls, FreeSlotFinder freeSlots, IClashService clashes)
{
    private const int PerKind = 3;
    private const int SlotsToTry = 20;
    private const int ClassesToFix = 5;
    private const int DaysToSearch = 14;

    /// <summary>Problems a different hall can solve.</summary>
    private static readonly HashSet<string> HallCodes =
        ["HALL_CLASH", "MAINTENANCE", "HALL_TOO_SMALL", "HALL_CLOSED", "MISSING_EQUIPMENT"];

    private const string OverWeeklyHours = "OVER_WEEKLY_HOURS";

    public async Task<FixPlan> PlanAsync(
        TimetableProblem problem,
        ProblemSession session,
        CancellationToken cancellationToken = default)
    {
        if (problem.Code == OverWeeklyHours)
        {
            return new FixPlan([],
                "Moving the class does not reduce the lecturer's hours. Give it to another lecturer " +
                "(see the lecturer suggestions for this offering).");
        }

        var fixes = problem.AffectsEveryDate
            ? await FixWholeSessionAsync(problem, session, cancellationToken)
            : await FixClassesAsync(problem, session, cancellationToken);

        var ranked = fixes.Select((f, i) => f with { Rank = i + 1 }).ToList();

        return new FixPlan(ranked, ranked.Count == 0
            ? "No free hall or time was found that removes this problem."
            : problem.AffectsEveryDate ? null
            : "These move one class each. Applying them needs Member 5's change handling; until then, edit the class by hand.");
    }

    // ---------- every date: move the whole session ----------

    private async Task<List<ClashFix>> FixWholeSessionAsync(
        TimetableProblem problem, ProblemSession session, CancellationToken ct)
    {
        var fixes = new List<ClashFix>();
        var ownIds = session.FutureClasses.Select(c => c.Class.OccurrenceId!.Value).ToList();
        var dates = session.FutureClasses.Select(c => c.Date).Distinct().Order().ToList();

        if (HallCodes.Contains(problem.Code) && dates.Count > 0)
        {
            var matches = await halls.FindAsync(new HallMatchRequest
            {
                Times = dates.Select(d => Range(d, session.Start, session.End)).ToList(),
                Students = session.Students,
                SessionType = session.SessionType,
                BatchId = session.BatchId,
                ExcludedOccurrenceIds = ownIds,
                ExcludedHallIds = [session.HallId]
            }, ct);

            foreach (var hall in matches)
            {
                if (fixes.Count == PerKind) break;

                if (await RemovesProblemAsync(problem.Code, session, dates, session.Start, session.End, hall.HallId, ownIds, ct))
                {
                    fixes.Add(new ClashFix(0, FixKind.OtherHall,
                        $"Move to {hall.Name} at the same time", hall.HallId, hall.Name,
                        session.Day, session.Start, session.End, null, null, true,
                        [$"{hall.Capacity} seats, {hall.SpareSeats} spare"]));
                }
            }
        }

        // Searched separately, so the same day is not crowded out by better-scored other days.
        var otherDays = TeachingDayRules.TeachingDays.Where(d => d != session.Day).ToList();
        fixes.AddRange(await TimeFixesAsync(problem, session, ownIds, FixKind.OtherTimeSameDay, [session.Day], ct));
        fixes.AddRange(await TimeFixesAsync(problem, session, ownIds, FixKind.OtherDay, otherDays, ct));
        return fixes;
    }

    private async Task<List<ClashFix>> TimeFixesAsync(
        TimetableProblem problem, ProblemSession session, IReadOnlyCollection<Guid> ownIds,
        FixKind kind, IReadOnlyCollection<DayOfWeek> days, CancellationToken ct)
    {
        var slots = await freeSlots.FindAsync(new FreeSlotRequest
        {
            SemesterId = session.SemesterId,
            BatchId = session.BatchId,
            LecturerId = session.LecturerId,
            GroupNumber = session.GroupNumber,
            Duration = session.End - session.Start,
            SessionType = session.SessionType,
            Recurrence = session.Recurrence,
            IsOnline = session.IsOnline,
            From = session.Recurrence == Recurrence.Once ? session.OnceDate : null,
            To = session.Recurrence == Recurrence.Once ? session.OnceDate?.AddDays(DaysToSearch - 1) : null,
            Days = days,
            Limit = SlotsToTry,
            ExcludedOccurrenceIds = ownIds
        }, ct);

        var list = new List<ClashFix>();

        foreach (var slot in slots)
        {
            if (list.Count == PerKind) break;
            if (slot.Day == session.Day && slot.Start == session.Start) continue;

            var hall = await PickHallAsync(problem, session, slot.Dates, slot.Start, slot.End, ownIds, ct);
            if (hall is null) continue;

            if (!await RemovesProblemAsync(problem.Code, session, slot.Dates, slot.Start, slot.End, hall.HallId, ownIds, ct))
                continue;

            var when = session.Recurrence == Recurrence.Once
                ? Inv($"{slot.FirstDate:ddd d MMM}, {slot.Start:HH\\:mm}–{slot.End:HH\\:mm}")
                : Inv($"{slot.Day}s {slot.Start:HH\\:mm}–{slot.End:HH\\:mm}");

            list.Add(new ClashFix(0, kind, $"Move to {when} in {hall.Name}", hall.HallId, hall.Name,
                slot.Day, slot.Start, slot.End,
                session.Recurrence == Recurrence.Once ? slot.FirstDate : null, null, true, slot.Reasons));
        }

        return list;
    }

    // ---------- some dates: move one class at a time ----------

    private async Task<List<ClashFix>> FixClassesAsync(
        TimetableProblem problem, ProblemSession session, CancellationToken ct)
    {
        var fixes = new List<ClashFix>();
        var affected = session.FutureClasses
            .Where(c => problem.OccurrenceIds.Contains(c.Class.OccurrenceId!.Value))
            .OrderBy(c => c.Date)
            .Take(ClassesToFix);

        foreach (var cls in affected)
        {
            var id = cls.Class.OccurrenceId!.Value;
            var fix = HallCodes.Contains(problem.Code)
                ? await OtherHallForClassAsync(problem, session, cls, id, ct)
                : null;

            fix ??= await OtherTimeForClassAsync(problem, session, cls, id, ct);

            if (fix is not null)
            {
                fixes.Add(fix);
            }
        }

        return fixes;
    }

    private async Task<ClashFix?> OtherHallForClassAsync(
        TimetableProblem problem, ProblemSession session, ScannedClass cls, Guid id, CancellationToken ct)
    {
        var matches = await halls.FindAsync(new HallMatchRequest
        {
            Times = [Range(cls.Date, session.Start, session.End)],
            Students = session.Students,
            SessionType = session.SessionType,
            BatchId = session.BatchId,
            ExcludedOccurrenceIds = [id],
            ExcludedHallIds = [session.HallId]
        }, ct);

        foreach (var hall in matches.Take(PerKind))
        {
            if (await RemovesProblemAsync(problem.Code, session, [cls.Date], session.Start, session.End, hall.HallId, [id], ct))
            {
                return new ClashFix(0, FixKind.OneClass,
                    Inv($"Move the {cls.Date:ddd d MMM} class to {hall.Name}, same time"),
                    hall.HallId, hall.Name, cls.Date.DayOfWeek, session.Start, session.End, cls.Date, id, false,
                    [$"{hall.Capacity} seats, {hall.SpareSeats} spare"]);
            }
        }

        return null;
    }

    private async Task<ClashFix?> OtherTimeForClassAsync(
        TimetableProblem problem, ProblemSession session, ScannedClass cls, Guid id, CancellationToken ct)
    {
        var slots = await freeSlots.FindAsync(new FreeSlotRequest
        {
            SemesterId = session.SemesterId,
            BatchId = session.BatchId,
            LecturerId = session.LecturerId,
            GroupNumber = session.GroupNumber,
            Duration = session.End - session.Start,
            SessionType = session.SessionType,
            Recurrence = Recurrence.Once,
            IsOnline = session.IsOnline,
            From = cls.Date,
            To = cls.Date.AddDays(DaysToSearch - 1),
            Limit = SlotsToTry,
            ExcludedOccurrenceIds = [id]
        }, ct);

        foreach (var slot in slots)
        {
            if (slot.FirstDate == cls.Date && slot.Start == session.Start) continue;

            var hall = await PickHallAsync(problem, session, [slot.FirstDate], slot.Start, slot.End, [id], ct);
            if (hall is null) continue;

            if (await RemovesProblemAsync(problem.Code, session, [slot.FirstDate], slot.Start, slot.End, hall.HallId, [id], ct))
            {
                return new ClashFix(0, FixKind.OneClass,
                    Inv($"Move the {cls.Date:ddd d MMM} class to {slot.FirstDate:ddd d MMM}, {slot.Start:HH\\:mm}–{slot.End:HH\\:mm} in {hall.Name}"),
                    hall.HallId, hall.Name, slot.Day, slot.Start, slot.End, slot.FirstDate, id, false, slot.Reasons);
            }
        }

        return null;
    }

    // ---------- helpers ----------

    /// <summary>
    /// A hall for a new time: the session's own hall when it is free and the problem is not
    /// about the hall (the smaller change), otherwise the best match.
    /// </summary>
    private async Task<HallMatch?> PickHallAsync(
        TimetableProblem problem, ProblemSession session, IReadOnlyList<DateOnly> dates,
        TimeOnly start, TimeOnly end, IReadOnlyCollection<Guid> ownIds, CancellationToken ct)
    {
        var matches = await halls.FindAsync(new HallMatchRequest
        {
            Times = dates.Select(d => Range(d, start, end)).ToList(),
            Students = session.Students,
            SessionType = session.SessionType,
            BatchId = session.BatchId,
            ExcludedOccurrenceIds = ownIds,
            ExcludedHallIds = HallCodes.Contains(problem.Code) ? [session.HallId] : []
        }, ct);

        return matches.FirstOrDefault(m => m.HallId == session.HallId) ?? matches.FirstOrDefault();
    }

    /// <summary>
    /// Checks the moved classes with the clash checker: no hard clash, and the problem's own
    /// code must be gone.
    /// </summary>
    private async Task<bool> RemovesProblemAsync(
        string code, ProblemSession session, IReadOnlyList<DateOnly> dates, TimeOnly start, TimeOnly end,
        Guid hallId, IReadOnlyCollection<Guid> replaced, CancellationToken ct)
    {
        var proposed = dates.Select(d => new ProposedClass
        {
            SubjectCode = session.SubjectCode,
            HallId = hallId,
            LecturerId = session.LecturerId,
            BatchId = session.BatchId,
            StartsAt = SriLankaTime.ToUtc(d, start),
            EndsAt = SriLankaTime.ToUtc(d, end),
            ExpectedStudents = session.Students,
            GroupNumber = session.GroupNumber,
            IsOnline = session.IsOnline
        }).ToList();

        var result = await clashes.CheckAsync(new ClashCheckRequest(proposed, replaced), ct);

        return !result.HasHardClashes &&
               result.Warnings.All(w => TimetableProblemScanner.WarningCode(w.Type) != code);
    }

    private static string Inv(FormattableString text) => FormattableString.Invariant(text);

    private static TimeRange Range(DateOnly date, TimeOnly start, TimeOnly end) =>
        new(SriLankaTime.ToUtc(date, start), SriLankaTime.ToUtc(date, end));
}
