using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Timetable;
using Timetable.Api.Data;
using Timetable.Api.Data.Conventions;
using Timetable.Api.Domain.Academic;
using Timetable.Application.Timetable.Clashes;
using Timetable.Application.Timetable.Generation;
using Timetable.Domain.Timetable;
using OccurrenceRow = Timetable.Api.Domain.Timetable.Occurrence;
using SessionRow = Timetable.Api.Domain.Timetable.Session;

namespace Timetable.Api.Services.Timetable;

/// <summary>400 or 409 errors of the timetable module.</summary>
public sealed class TimetableException(int status, string code, string title, string detail)
    : ApiException(status, code, title, detail);

/// <summary>The result of saving a session: either saved, or refused because of clashes.</summary>
public sealed record SessionOutcome(SessionSavedDto? Saved, ClashCheckDto? Clashes);

/// <summary>
/// Creates, changes and deletes weekly sessions and keeps their dated classes in step.
/// Every save runs the clash checker first; the database exclusion constraints catch the rare
/// case of two people saving at the same moment.
/// </summary>
public sealed class SessionService(
    ApplicationDbContext db,
    OccurrenceGenerator generator,
    IClashService clashes,
    TimeProvider clock)
{
    // A CA exam is one session with a class per room at the same time: it counts as one class,
    // in as many rooms as it has classes. Any other session is in one room (its HallId).
    private static readonly Expression<Func<SessionRow, SessionDto>> ToDto = s => new SessionDto(
        s.Id, s.OfferingId, s.Offering.SemesterId, s.Offering.Subject.Code, s.Offering.Subject.Name,
        s.Offering.BatchId, s.Offering.Batch.Name, s.LecturerId, s.Lecturer.Title + " " + s.Lecturer.FullName,
        s.HallId, s.Hall.Name, s.DayOfWeek, s.StartTime, s.EndTime, s.SessionType, s.Recurrence, s.OnceDate, s.Source,
        s.IsOnline, s.GroupNumber,
        s.Source == SessionSource.Exam
            ? s.Occurrences.Where(o => o.Status != OccurrenceStatus.Cancelled).Select(o => o.Date).Distinct().Count()
            : s.Occurrences.Count(o => o.Status != OccurrenceStatus.Cancelled),
        s.Source == SessionSource.Exam
            ? s.Occurrences.Where(o => o.Status != OccurrenceStatus.Cancelled).Select(o => o.HallId).Distinct().Count()
            : 1,
        s.Occurrences.Where(o => o.ExamBookingId != null).Select(o => o.ExamBookingId).FirstOrDefault(),
        s.CreatedAt, s.UpdatedAt);

    public Task<PagedResult<SessionDto>> ListAsync(SessionQuery query, CancellationToken ct)
    {
        var q = db.Sessions.AsNoTracking();
        if (query.SemesterId is { } semesterId) q = q.Where(s => s.Offering.SemesterId == semesterId);
        if (query.OfferingId is { } offeringId) q = q.Where(s => s.OfferingId == offeringId);
        if (query.BatchId is { } batchId) q = q.Where(s => s.Offering.BatchId == batchId);
        if (query.LecturerId is { } lecturerId) q = q.Where(s => s.LecturerId == lecturerId);
        // An exam's other rooms are classes of its session in other halls: show it there too.
        if (query.HallId is { } hallId)
            q = q.Where(s => s.HallId == hallId ||
                             (s.Source == SessionSource.Exam &&
                              s.Occurrences.Any(o => o.HallId == hallId && o.Status != OccurrenceStatus.Cancelled)));
        if (query.SearchPattern is { } p)
            q = q.Where(s => EF.Functions.ILike(s.Offering.Subject.Code, p) ||
                             EF.Functions.ILike(s.Offering.Subject.Name, p) ||
                             EF.Functions.ILike(s.Offering.Batch.Name, p));

        // Days are stored as text ("MONDAY"), so they are put in week order explicitly.
        return q.OrderBy(s =>
                s.DayOfWeek == DayOfWeek.Monday ? 1 :
                s.DayOfWeek == DayOfWeek.Tuesday ? 2 :
                s.DayOfWeek == DayOfWeek.Wednesday ? 3 :
                s.DayOfWeek == DayOfWeek.Thursday ? 4 :
                s.DayOfWeek == DayOfWeek.Friday ? 5 :
                s.DayOfWeek == DayOfWeek.Saturday ? 6 : 7)
            .ThenBy(s => s.StartTime)
            .ThenBy(s => s.Offering.Subject.Code)
            .Select(ToDto)
            .ToPagedAsync(query, ct);
    }

    public async Task<SessionDto> GetAsync(Guid id, CancellationToken ct) =>
        await db.Sessions.AsNoTracking().Where(s => s.Id == id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Session", id);

    /// <summary>Checks a proposed session without saving anything.</summary>
    public async Task<ClashCheckDto> ValidateAsync(SessionRequest request, CancellationToken ct)
    {
        var offering = await LoadOfferingAsync(request.OfferingId, ct);
        await TimetableGuards.EnsureAllocatedAsync(db, request.OfferingId, request.LecturerId, ct);
        var classes = await FutureClassesAsync(Guid.NewGuid(), request, offering, ct);
        var result = await clashes.CheckAsync(new ClashCheckRequest(ToProposed(classes, offering)), ct);

        return ToCheckDto(result, classes.Count);
    }

    public async Task<SessionOutcome> CreateAsync(SessionRequest request, CancellationToken ct)
    {
        var offering = await LoadOfferingAsync(request.OfferingId, ct);
        EnsureOpen(offering);
        await TimetableGuards.EnsureAllocatedAsync(db, request.OfferingId, request.LecturerId, ct);

        var sessionId = Guid.CreateVersion7();
        var classes = await FutureClassesAsync(sessionId, request, offering, ct);

        if (classes.Count == 0)
        {
            throw new TimetableException(StatusCodes.Status400BadRequest, "NO_CLASS_DATES",
                "No class dates",
                "This pattern gives no future teaching dates in the semester.");
        }

        var result = await clashes.CheckAsync(new ClashCheckRequest(ToProposed(classes, offering)), ct);

        if (result.HasHardClashes)
        {
            return new SessionOutcome(null, ToCheckDto(result, classes.Count));
        }

        var session = new SessionRow { Id = sessionId, OfferingId = request.OfferingId };
        Apply(session, request);
        db.Sessions.Add(session);
        db.Occurrences.AddRange(classes.Select(c => ToRow(c, new OccurrenceRow())));
        await db.SaveChangesAsync(ct);

        return new SessionOutcome(
            new SessionSavedDto(await GetAsync(sessionId, ct), ToItems(result.Warnings)), null);
    }

    /// <summary>
    /// Changes a session and regenerates its future classes. Past classes, and classes that
    /// were cancelled or moved one by one, stay as they are.
    /// </summary>
    public async Task<SessionOutcome> UpdateAsync(Guid id, SessionRequest request, CancellationToken ct)
    {
        var session = await db.Sessions.Include(s => s.Occurrences).FirstOrDefaultAsync(s => s.Id == id, ct)
                      ?? throw new NotFoundException("Session", id);

        // A CA exam has one class per room; regenerating it here would drop all but one room.
        if (session.Source == SessionSource.Exam) throw ExamSession();

        if (request.OfferingId != session.OfferingId)
        {
            throw new TimetableException(StatusCodes.Status400BadRequest, "OFFERING_CHANGE",
                "Offering cannot change",
                "A session cannot move to another subject or batch. Create a new session instead.");
        }

        var offering = await LoadOfferingAsync(session.OfferingId, ct);
        EnsureOpen(offering);
        await TimetableGuards.EnsureAllocatedAsync(db, session.OfferingId, request.LecturerId, ct);

        var existing = session.Occurrences.Select(ToRules).ToList();
        var fresh = await AllClassesAsync(session.Id, request, offering, ct);

        // Classes changed one by one (Member 5's session_changes), with the date each was first
        // on, so a class moved to another week is not generated again on its old date.
        var changed = (await db.SessionChanges.AsNoTracking()
                .Where(c => c.Occurrence.SessionId == id)
                .OrderBy(c => c.Id) // UUID v7: oldest first
                .Select(c => new { c.OccurrenceId, c.PreviousDate })
                .ToListAsync(ct))
            .GroupBy(c => c.OccurrenceId)
            .ToDictionary(g => g.Key, g => g.First().PreviousDate);

        var plan = RegenerationPlanner.Plan(existing, fresh, changed, clock.GetUtcNow());

        var proposed = ToProposed(plan.ToAdd, offering)
            .Concat(plan.ToUpdate.Select(o => ToProposed(o, offering) with { OccurrenceId = o.Id }))
            .ToList();

        var result = await clashes.CheckAsync(
            new ClashCheckRequest(proposed, plan.ToRemove.Select(o => o.Id).ToList()), ct);

        if (result.HasHardClashes)
        {
            return new SessionOutcome(null, ToCheckDto(result, proposed.Count));
        }

        Apply(session, request);

        // An approved extra, makeup or revision class keeps its type when it is edited. Only when
        // it is made to repeat does it become part of the normal timetable.
        if (request.Recurrence != Recurrence.Once) session.Source = SessionSource.Timetable;

        var rows = session.Occurrences.ToDictionary(o => o.Id);
        foreach (var updated in plan.ToUpdate) ToRow(updated, rows[updated.Id]);
        foreach (var removed in plan.ToRemove) db.Occurrences.Remove(rows[removed.Id]);
        db.Occurrences.AddRange(plan.ToAdd.Select(c => ToRow(c, new OccurrenceRow())));

        await db.SaveChangesAsync(ct);

        return new SessionOutcome(new SessionSavedDto(await GetAsync(id, ct), ToItems(result.Warnings)), null);
    }

    /// <summary>
    /// Deletes a session and its future classes. Past classes stay as history. A CA exam's session
    /// is refused (409 EXAM_SESSION): deleting it here would leave the exam SCHEDULED with no rooms.
    /// </summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var session = await LoadWithClassesAsync(id, ct);
        if (session.Source == SessionSource.Exam) throw ExamSession();
        await RemoveAsync(session, ct);
    }

    /// <summary>
    /// For the CA exam planner only: frees every room of an exam it is cancelling or moving, by
    /// deleting the exam's session and its future classes.
    /// </summary>
    public async Task DeleteExamSessionAsync(Guid id, CancellationToken ct)
    {
        var session = await LoadWithClassesAsync(id, ct);
        if (session.Source != SessionSource.Exam)
        {
            throw new InvalidOperationException($"Session {id} is not a CA exam.");
        }

        await RemoveAsync(session, ct);
    }

    private async Task<SessionRow> LoadWithClassesAsync(Guid id, CancellationToken ct) =>
        await db.Sessions.Include(s => s.Occurrences).FirstOrDefaultAsync(s => s.Id == id, ct)
        ?? throw new NotFoundException("Session", id);

    private async Task RemoveAsync(SessionRow session, CancellationToken ct)
    {
        EnsureOpen(await LoadOfferingAsync(session.OfferingId, ct));

        var now = clock.GetUtcNow();
        db.Occurrences.RemoveRange(session.Occurrences.Where(o => o.StartsAt > now));
        db.Sessions.Remove(session);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<OccurrenceDto>> ListOccurrencesAsync(OccurrenceQuery query, CancellationToken ct)
    {
        var q = TimetableQueries.LiveOccurrences(db).Where(o => o.Date >= query.From && o.Date <= query.To);
        if (query.SemesterId is { } semesterId) q = q.Where(o => o.Session.Offering.SemesterId == semesterId);
        if (query.BatchId is { } batchId) q = q.Where(o => o.BatchId == batchId);
        if (query.LecturerId is { } lecturerId) q = q.Where(o => o.LecturerId == lecturerId);
        if (query.HallId is { } hallId) q = q.Where(o => o.HallId == hallId);

        var rows = await q.OrderBy(o => o.StartsAt)
            .Select(o => new
            {
                o.Id, o.SessionId, o.Date, o.StartsAt, o.EndsAt,
                SubjectCode = o.Session.Offering.Subject.Code, o.Session.SessionType,
                o.BatchId, BatchName = o.Batch.Name, o.GroupNumber,
                o.LecturerId, LecturerName = o.Lecturer.Title + " " + o.Lecturer.FullName,
                o.HallId, HallName = o.Hall.Name, o.IsOnline, o.Status
            })
            .ToListAsync(ct);

        return rows.Select(o => new OccurrenceDto(
                o.Id, o.SessionId, o.Date,
                TimeOnly.FromDateTime(SriLankaTime.ToLocal(o.StartsAt)),
                TimeOnly.FromDateTime(SriLankaTime.ToLocal(o.EndsAt)),
                o.StartsAt, o.EndsAt, o.SubjectCode, o.SessionType, o.BatchId, o.BatchName,
                o.GroupNumber, o.LecturerId, o.LecturerName, o.HallId, o.HallName, o.IsOnline, o.Status))
            .ToList();
    }

    // ---------- helpers ----------

    private sealed record OfferingFacts(
        Guid SemesterId, SemesterStatus SemesterStatus, Guid BatchId, string SubjectCode, int ExpectedStudents);

    private async Task<OfferingFacts> LoadOfferingAsync(Guid offeringId, CancellationToken ct) =>
        await db.Offerings.AsNoTracking()
            .Where(o => o.Id == offeringId)
            .Select(o => new OfferingFacts(
                o.SemesterId, o.Semester.Status, o.BatchId, o.Subject.Code, o.ExpectedStudents))
            .FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Offering", offeringId);

    /// <summary>
    /// 409 EXAM_SESSION: a CA exam has one class per room, so editing or deleting its session here
    /// would drop rooms or leave the exam SCHEDULED. It is moved or cancelled on the CA Exams page.
    /// </summary>
    private static TimetableException ExamSession() =>
        new(StatusCodes.Status409Conflict, "EXAM_SESSION",
            "CA exam", "This class is a CA exam. Move or cancel it on the CA Exams page.");

    private static void EnsureOpen(OfferingFacts offering)
    {
        if (offering.SemesterStatus == SemesterStatus.Closed)
        {
            throw new TimetableException(StatusCodes.Status409Conflict, "SEMESTER_CLOSED",
                "Semester is closed", "The timetable of a CLOSED semester cannot change.");
        }
    }

    /// <summary>Every class date of the pattern, past ones included.</summary>
    private async Task<IReadOnlyList<Occurrence>> AllClassesAsync(
        Guid sessionId, SessionRequest request, OfferingFacts offering, CancellationToken ct)
    {
        Session pattern;
        try
        {
            pattern = new Session(
                sessionId, request.OfferingId, request.LecturerId, request.HallId, request.DayOfWeek,
                request.StartTime, request.EndTime, request.SessionType, request.Recurrence,
                SessionSource.Timetable, request.OnceDate, request.IsOnline, request.GroupNumber);

            return await generator.GenerateAsync(
                pattern, new SessionContext(offering.SemesterId, offering.BatchId, request.LecturerId), ct);
        }
        catch (ArgumentException e)
        {
            // The validator catches most of these; the calendar refuses a one-off date on a day off.
            throw new TimetableException(StatusCodes.Status400BadRequest, "INVALID_SESSION",
                "Invalid session", e.Message.Split(" (Parameter")[0]);
        }
    }

    /// <summary>Only classes that have not started yet are created.</summary>
    private async Task<IReadOnlyList<Occurrence>> FutureClassesAsync(
        Guid sessionId, SessionRequest request, OfferingFacts offering, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return (await AllClassesAsync(sessionId, request, offering, ct)).Where(c => c.StartsAt > now).ToList();
    }

    private static List<ProposedClass> ToProposed(IEnumerable<Occurrence> classes, OfferingFacts offering) =>
        classes.Select(c => ToProposed(c, offering)).ToList();

    private static ProposedClass ToProposed(Occurrence c, OfferingFacts offering) => new()
    {
        SubjectCode = offering.SubjectCode,
        HallId = c.HallId,
        LecturerId = c.LecturerId,
        BatchId = c.BatchId,
        StartsAt = c.StartsAt,
        EndsAt = c.EndsAt,
        ExpectedStudents = offering.ExpectedStudents,
        GroupNumber = c.GroupNumber,
        IsOnline = c.IsOnline
    };

    private static void Apply(SessionRow session, SessionRequest request)
    {
        session.LecturerId = request.LecturerId;
        session.HallId = request.HallId;
        session.DayOfWeek = request.DayOfWeek;
        session.StartTime = request.StartTime;
        session.EndTime = request.EndTime;
        session.SessionType = request.SessionType;
        session.Recurrence = request.Recurrence;
        session.OnceDate = request.OnceDate;
        session.IsOnline = request.IsOnline;
        session.GroupNumber = request.GroupNumber;
    }

    private static Occurrence ToRules(OccurrenceRow row) => new()
    {
        Id = row.Id,
        SessionId = row.SessionId,
        Date = row.Date,
        StartsAt = row.StartsAt,
        EndsAt = row.EndsAt,
        HallId = row.HallId,
        LecturerId = row.LecturerId,
        BatchId = row.BatchId,
        GroupNumber = row.GroupNumber,
        IsOnline = row.IsOnline,
        Status = row.Status
    };

    private static OccurrenceRow ToRow(Occurrence c, OccurrenceRow row)
    {
        // New rows take the generated id; updated rows already have it (the planner keeps ids).
        if (row.Id != c.Id) row.Id = c.Id;
        row.SessionId = c.SessionId;
        row.Date = c.Date;
        row.StartsAt = c.StartsAt.ToUniversalTime();
        row.EndsAt = c.EndsAt.ToUniversalTime();
        row.HallId = c.HallId;
        row.LecturerId = c.LecturerId;
        row.BatchId = c.BatchId;
        row.GroupNumber = c.GroupNumber;
        row.IsOnline = c.IsOnline;
        row.Status = c.Status;
        return row;
    }

    private static ClashCheckDto ToCheckDto(ClashResult result, int classCount) => new(
        result.HasHardClashes,
        classCount,
        result.HardClashes.Select(c => new ClashItemDto(c.Code, c.Message, LocalDate(c.Proposed))).ToList(),
        ToItems(result.Warnings));

    private static List<ClashItemDto> ToItems(IEnumerable<ClashWarning> warnings) =>
        warnings.Select(w => new ClashItemDto(
                NameCase.ToSnakeCase(w.Type.ToString()).ToUpperInvariant(), w.Message, LocalDate(w.Proposed)))
            .ToList();

    private static DateOnly LocalDate(ProposedClass c) => DateOnly.FromDateTime(SriLankaTime.ToLocal(c.StartsAt));
}
