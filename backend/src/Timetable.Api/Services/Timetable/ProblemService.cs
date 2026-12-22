using Microsoft.EntityFrameworkCore;
using Timetable.Api.Contracts.Timetable;
using Timetable.Api.Data;
using Timetable.Application.Timetable.Clashes;
using Timetable.Application.Timetable.Problems;
using Timetable.Domain.Timetable;
using SessionRow = Timetable.Api.Domain.Timetable.Session;

namespace Timetable.Api.Services.Timetable;

/// <summary>
/// Lists the problems in a semester's saved timetable and ranks fixes for one of them.
/// The checking itself is <see cref="TimetableProblemScanner"/> and <see cref="ClashFixPlanner"/>.
/// </summary>
public sealed class ProblemService(
    ApplicationDbContext db,
    TimetableProblemScanner scanner,
    ClashFixPlanner planner,
    TimeProvider clock)
{
    public async Task<IReadOnlyList<TimetableProblemDto>> ListAsync(ProblemQuery query, CancellationToken ct)
    {
        var sessions = db.Sessions.AsNoTracking().Where(s => s.Offering.SemesterId == query.SemesterId);
        if (query.BatchId is { } batchId) sessions = sessions.Where(s => s.Offering.BatchId == batchId);

        var (rows, problems) = await ScanAsync(sessions, ct);

        return problems
            .Where(p => query.Severity is null || p.Severity == query.Severity)
            .Select(p => ToDto(p, rows[p.SessionId]))
            .OrderBy(p => p.Severity)
            .ThenBy(p => DayOrder(p.DayOfWeek))
            .ThenBy(p => p.StartTime)
            .ThenBy(p => p.SubjectCode, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// How many problems would stop a class being saved today. Member 2's "activate semester"
    /// rule can refuse while this is above zero.
    /// </summary>
    public async Task<int> CountBlockingAsync(Guid semesterId, CancellationToken ct)
    {
        var (_, problems) = await ScanAsync(
            db.Sessions.AsNoTracking().Where(s => s.Offering.SemesterId == semesterId), ct);

        return problems.Count(p => p.Severity == ProblemSeverity.Blocking);
    }

    public async Task<ClashFixesDto> GetFixesAsync(string problemId, CancellationToken ct)
    {
        if (!TimetableProblemScanner.TryParseProblemId(problemId, out var sessionId, out var code))
        {
            throw NotFound(problemId);
        }

        var (rows, problems) = await ScanAsync(db.Sessions.AsNoTracking().Where(s => s.Id == sessionId), ct);
        var problem = problems.FirstOrDefault(p => p.Code == code) ?? throw NotFound(problemId);
        var row = rows[sessionId];

        var plan = await planner.PlanAsync(problem, new ProblemSession
        {
            SessionId = row.Id,
            SemesterId = row.SemesterId,
            BatchId = row.BatchId,
            LecturerId = row.LecturerId,
            HallId = row.HallId,
            GroupNumber = row.GroupNumber,
            IsOnline = row.IsOnline,
            SessionType = row.SessionType,
            Recurrence = row.Recurrence,
            Day = row.DayOfWeek,
            Start = row.StartTime,
            End = row.EndTime,
            OnceDate = row.OnceDate,
            Students = row.Students,
            SubjectCode = row.SubjectCode,
            FutureClasses = row.FutureClasses
        }, ct);

        var fixes = plan.Fixes
            .Select(f => new ClashFixDto(
                f.Rank, f.Kind, f.Description, f.HallId, f.HallName, f.Day, f.Start, f.End, f.Date,
                f.OccurrenceId, f.ApplyNow, f.Reasons,
                f.Kind != FixKind.OneClass
                    ? new SessionRequest(
                        row.OfferingId, row.LecturerId, f.HallId, f.Day, f.Start, f.End, row.SessionType,
                        row.Recurrence, row.Recurrence == Recurrence.Once ? f.Date ?? row.OnceDate : null,
                        row.IsOnline, row.GroupNumber)
                    : null))
            .ToList();

        return new ClashFixesDto(ToDto(problem, row), fixes, plan.Note);
    }

    // ---------- loading ----------

    private sealed record LoadedSession(
        Guid Id, Guid OfferingId, Guid SemesterId, Guid BatchId, string BatchName, string SubjectCode,
        int Students, Guid LecturerId, string LecturerName, Guid HallId, string HallName,
        DayOfWeek DayOfWeek, TimeOnly StartTime, TimeOnly EndTime, SessionType SessionType,
        Recurrence Recurrence, DateOnly? OnceDate, bool IsOnline, int? GroupNumber)
    {
        public List<ScannedClass> FutureClasses { get; } = [];
    }

    private async Task<(Dictionary<Guid, LoadedSession> Rows, IReadOnlyList<TimetableProblem> Problems)> ScanAsync(
        IQueryable<SessionRow> sessions, CancellationToken ct)
    {
        var rows = await sessions
            .Select(s => new LoadedSession(
                s.Id, s.OfferingId, s.Offering.SemesterId, s.Offering.BatchId, s.Offering.Batch.Name,
                s.Offering.Subject.Code, s.Offering.ExpectedStudents, s.LecturerId,
                s.Lecturer.Title + " " + s.Lecturer.FullName, s.HallId, s.Hall.Name, s.DayOfWeek,
                s.StartTime, s.EndTime, s.SessionType, s.Recurrence, s.OnceDate, s.IsOnline, s.GroupNumber))
            .ToDictionaryAsync(s => s.Id, ct);

        if (rows.Count == 0)
        {
            return (rows, []);
        }

        var ids = rows.Keys.ToList();
        var classes = await db.Occurrences.AsNoTracking()
            .Where(o => ids.Contains(o.SessionId) && o.Status != OccurrenceStatus.Cancelled)
            .Select(o => new
            {
                o.Id, o.SessionId, o.Date, o.StartsAt, o.EndsAt, o.HallId, o.LecturerId, o.BatchId,
                o.GroupNumber, o.IsOnline, o.ExamBookingId
            })
            .ToListAsync(ct);

        var now = clock.GetUtcNow();
        var liveCounts = classes.GroupBy(c => c.SessionId).ToDictionary(g => g.Key, g => g.Count());

        foreach (var c in classes.Where(c => c.StartsAt > now).OrderBy(c => c.StartsAt))
        {
            var session = rows[c.SessionId];
            session.FutureClasses.Add(new ScannedClass(c.SessionId, c.Date, new ProposedClass
            {
                SubjectCode = session.SubjectCode,
                HallId = c.HallId,
                LecturerId = c.LecturerId,
                BatchId = c.BatchId,
                StartsAt = c.StartsAt,
                EndsAt = c.EndsAt,
                ExpectedStudents = session.Students,
                GroupNumber = c.GroupNumber,
                IsOnline = c.IsOnline,
                OccurrenceId = c.Id,
                ExamBookingId = c.ExamBookingId
            }));
        }

        var problems = await scanner.ScanAsync(
            rows.Values.SelectMany(s => s.FutureClasses).ToList(),
            rows.Values.Select(s => new ScannedSession(s.Id, liveCounts.GetValueOrDefault(s.Id))).ToList(),
            ct);

        return (rows, problems);
    }

    private static TimetableProblemDto ToDto(TimetableProblem p, LoadedSession s) => new(
        p.Id, p.Code, p.Severity, p.Message, s.Id, s.SubjectCode, s.BatchName, s.GroupNumber,
        s.LecturerName.Trim(), s.HallName, s.DayOfWeek, s.StartTime, s.EndTime, p.Dates, p.AffectsEveryDate);

    private static int DayOrder(DayOfWeek day) => ((int)day + 6) % 7;

    private static TimetableException NotFound(string problemId) =>
        new(StatusCodes.Status404NotFound, "NOT_FOUND", "Problem not found",
            $"There is no problem {problemId} now. It may have been fixed already.");
}
