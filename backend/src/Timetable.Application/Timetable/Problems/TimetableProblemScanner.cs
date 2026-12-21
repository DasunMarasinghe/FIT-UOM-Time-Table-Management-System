using System.Text;
using Timetable.Application.Timetable.Clashes;
using Timetable.Domain.Timetable;

namespace Timetable.Application.Timetable.Problems;

public enum ProblemSeverity
{
    /// <summary>Would stop the class from being saved today.</summary>
    Blocking,

    /// <summary>Allowed, but the coordinator should look at it.</summary>
    Warning
}

/// <summary>A saved future class to re-check, with the session it belongs to.</summary>
/// <param name="Class">The class as the clash checker sees it; its OccurrenceId must be set.</param>
public sealed record ScannedClass(Guid SessionId, DateOnly Date, ProposedClass Class);

/// <param name="LiveClassCount">Classes of the session that are not deleted, past ones included.</param>
public sealed record ScannedSession(Guid SessionId, int LiveClassCount);

/// <summary>One kind of problem in one session, over one or more of its dates.</summary>
/// <param name="Id">"{sessionId}-{CODE}": stays the same while the problem lasts.</param>
/// <param name="AffectsEveryDate">True when every future class of the session has the problem.</param>
public sealed record TimetableProblem(
    string Id,
    string Code,
    ProblemSeverity Severity,
    Guid SessionId,
    IReadOnlyList<DateOnly> Dates,
    IReadOnlyList<Guid> OccurrenceIds,
    bool AffectsEveryDate,
    string Message);

/// <summary>
/// Finds problems in an already saved timetable. The database stops overlapping classes, but
/// other problems appear after saving: a hall goes under maintenance, a lecturer becomes
/// unavailable, a batch grows, or a rule changes. Every future class is re-checked with the
/// clash checker in one call, as if it were proposed again.
/// </summary>
public sealed class TimetableProblemScanner(IClashService clashes)
{
    public const string NoClasses = "NO_CLASSES";

    /// <summary>Length of a GUID written as text with dashes ("D" format).</summary>
    private const int GuidTextLength = 36;

    public async Task<IReadOnlyList<TimetableProblem>> ScanAsync(
        IReadOnlyList<ScannedClass> futureClasses,
        IReadOnlyCollection<ScannedSession> sessions,
        CancellationToken cancellationToken = default)
    {
        if (futureClasses.Any(c => c.Class.OccurrenceId is null))
        {
            throw new ArgumentException("Every scanned class needs its occurrence id.", nameof(futureClasses));
        }

        var problems = new List<TimetableProblem>();

        // Rollover leaves a session with no classes when its copied pattern no longer fits.
        problems.AddRange(sessions
            .Where(s => s.LiveClassCount == 0)
            .Select(s => new TimetableProblem(
                ProblemId(s.SessionId, NoClasses), NoClasses, ProblemSeverity.Blocking, s.SessionId,
                [], [], true, "This session has no classes. Give it a time that fits the semester.")));

        if (futureClasses.Count == 0)
        {
            return problems;
        }

        // Each class is excluded as itself, so it never clashes with its own saved row, while
        // pairs among the scanned classes are still compared with each other.
        var result = await clashes.CheckAsync(
            new ClashCheckRequest(futureClasses.Select(c => c.Class).ToList()), cancellationToken);

        var byOccurrence = futureClasses.ToDictionary(c => c.Class.OccurrenceId!.Value);
        var classesPerSession = futureClasses.GroupBy(c => c.SessionId).ToDictionary(g => g.Key, g => g.Count());

        var found = result.HardClashes
            .Select(c => (Class: byOccurrence[c.Proposed.OccurrenceId!.Value], c.Code, ProblemSeverity.Blocking, c.Message))
            .Concat(result.Warnings
                .Select(w => (Class: byOccurrence[w.Proposed.OccurrenceId!.Value], Code: WarningCode(w.Type),
                    ProblemSeverity.Warning, w.Message)));

        problems.AddRange(found
            .GroupBy(f => (f.Class.SessionId, f.Code))
            .Select(g =>
            {
                var classes = g.Select(f => f.Class).DistinctBy(c => c.Class.OccurrenceId).OrderBy(c => c.Date).ToList();
                var first = g.OrderBy(f => f.Class.Date).First();

                return new TimetableProblem(
                    ProblemId(g.Key.SessionId, g.Key.Code),
                    g.Key.Code,
                    first.Item3,
                    g.Key.SessionId,
                    classes.Select(c => c.Date).Distinct().ToList(),
                    classes.Select(c => c.Class.OccurrenceId!.Value).ToList(),
                    classes.Count == classesPerSession[g.Key.SessionId],
                    first.Message);
            }));

        return problems
            .OrderBy(p => p.Severity)
            .ThenBy(p => p.Dates.Count == 0 ? DateOnly.MinValue : p.Dates[0])
            .ThenBy(p => p.Code, StringComparer.Ordinal)
            .ToList();
    }

    public static string ProblemId(Guid sessionId, string code) => $"{sessionId}-{code}";

    /// <summary>Splits "{sessionId}-{CODE}"; false when the id is not in that form.</summary>
    public static bool TryParseProblemId(string id, out Guid sessionId, out string code)
    {
        code = string.Empty;
        sessionId = Guid.Empty;

        // The GUID contains dashes itself, so split at its fixed length, not at the first dash.
        return id.Length > GuidTextLength + 1 && id[GuidTextLength] == '-' &&
               Guid.TryParse(id[..GuidTextLength], out sessionId) &&
               (code = id[(GuidTextLength + 1)..]).Length > 0;
    }

    /// <summary>HallTooSmall -> HALL_TOO_SMALL, matching the API's codes.</summary>
    public static string WarningCode(ClashWarningType type)
    {
        var name = type.ToString();
        var code = new StringBuilder();

        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]))
            {
                code.Append('_');
            }

            code.Append(char.ToUpperInvariant(name[i]));
        }

        return code.ToString();
    }
}
