using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Exams;
using Timetable.Api.Contracts.Timetable;
using Timetable.Api.Data;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Common;
using Timetable.Api.Domain.Exams;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Domain.Notifications;
using Timetable.Api.Services.Notifications;
using Timetable.Api.Services.Timetable;
using Timetable.Application.Exams;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Services.Exams;

/// <summary>Who is calling: the Identity user id and the roles in their token.</summary>
public sealed record ExamCaller(string UserId, IReadOnlySet<string> Roles)
{
    public bool IsCoordinator => Roles.Contains(Domain.Identity.Roles.Coordinator);
    public bool IsAdmin => Roles.Contains(Domain.Identity.Roles.Admin);
    public bool IsLecturer => Roles.Contains(Domain.Identity.Roles.Lecturer);
    public bool IsHallManager => Roles.Contains(Domain.Identity.Roles.HallManager);
}

/// <summary>400, 403 and 409 errors of the CA exam planner.</summary>
public sealed class ExamException(int status, string code, string title, string detail)
    : ApiException(status, code, title, detail);

/// <summary>
/// CA exams (Member 2): finds times, books the rooms, seats the batch by index number, and
/// moves or cancels an exam.
///
/// Every room is a class in the timetable: the first (largest) is booked through
/// <see cref="SessionService"/> with source EXAM, which runs the clash checks, and each other
/// room is a class of the same one-off session. All of them carry the exam's id, so the
/// lecturer and batch clash rules let the rooms of one exam run together while the hall rule
/// still keeps every room to one booking (migration ExamRoomsAsClasses). Bookings take a
/// transaction-level lock, so two exams cannot take the same room at the same moment.
///
/// Booking, moving and cancelling tells the batch, the lecturer, the managers of the rooms and
/// the coordinators.
/// </summary>
public sealed class ExamService(
    ApplicationDbContext db,
    ExamTimeFinder finder,
    SessionService sessions,
    INotificationService notifications,
    TimeProvider clock)
{
    /// <summary>Any fixed number: the key of the lock that makes exam bookings take turns.</summary>
    private const long BookingLockKey = 0x4341_4558_414D; // "CAEXAM"

    // ---------- Options ----------

    public async Task<ExamOptionsDto> FindOptionsAsync(ExamCaller caller, ExamOptionsRequest input, CancellationToken ct)
    {
        var offering = await LoadOfferingAsync(input.OfferingId, ct);
        var lecturerId = await ResolveInvigilatorAsync(caller, offering, ct);
        var students = await StudentsAsync(offering.BatchId, ct);
        var seatable = EnsureSeatable(students, offering);

        var request = await TimeRequestAsync(offering, lecturerId, students.Count, input.DurationMinutes,
            input.VenueType, input.SeatMarginPercent, input.From, input.To, input.Days, examId: null, ct);

        await EnsureEnoughSeatsAsync(input.VenueType, input.SeatMarginPercent, students.Count, ct);

        var options = await finder.FindAsync(request, ct);
        var buildings = await BuildingNamesAsync(ct);

        return new ExamOptionsDto(
            offering.Id, offering.SubjectCode, offering.BatchName, students.Count,
            students.Count - seatable,
            options.Select(o =>
            {
                var plan = ExamSeating.Seat(students, SeatingRooms(o.Rooms.Rooms));
                return new ExamOptionDto(
                    o.Date, o.Start, o.End, o.Score, o.Reasons, o.Rooms.TotalSeats, o.Rooms.OneBuilding,
                    o.Rooms.Rooms.Select(r => RoomDto(r, plan, buildings)).ToList());
            }).ToList());
    }

    // ---------- Book ----------

    public async Task<ExamBookedDto> BookAsync(ExamCaller caller, BookExamRequest input, CancellationToken ct)
    {
        var offering = await LoadOfferingAsync(input.OfferingId, ct);
        EnsureOpen(offering);
        var lecturerId = await ResolveInvigilatorAsync(caller, offering, ct);
        var students = await StudentsAsync(offering.BatchId, ct);
        EnsureSeatable(students, offering);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockBookingsAsync(ct);

        var exam = new ExamBooking
        {
            OfferingId = offering.Id,
            DurationMinutes = input.DurationMinutes,
            VenueType = input.VenueType,
            SeatMarginPercent = input.SeatMarginPercent,
            RequestedByUserId = caller.UserId,
        };

        var unseated = await PlaceAsync(exam, offering, lecturerId, students, input.Date, input.StartTime, input.HallIds, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var dto = await GetDtoAsync(exam.Id, ct);
        await NotifyAsync(caller, dto, lecturerId, [], $"CA exam scheduled: {dto.SubjectCode}",
            $"{dto.SubjectCode} CA exam for {dto.BatchName}: {When(dto)}. {Rooms(dto)}", ct);
        return new ExamBookedDto(dto, unseated);
    }

    // ---------- Move ----------

    public async Task<ExamBookedDto> MoveAsync(ExamCaller caller, Guid id, MoveExamRequest input, CancellationToken ct)
    {
        var exam = await db.ExamBookings.Include(e => e.Rooms).SingleOrDefaultAsync(e => e.Id == id, ct)
                   ?? throw new NotFoundException("CA exam", id);
        var offering = await LoadOfferingAsync(exam.OfferingId, ct);
        EnsureOpen(offering);
        var lecturerId = await ResolveInvigilatorAsync(caller, offering, ct);
        EnsureChangeable(exam, "moved");
        var students = await StudentsAsync(offering.BatchId, ct);
        EnsureSeatable(students, offering);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockBookingsAsync(ct);

        var before = await GetDtoAsync(id, ct);

        // Release the old rooms first, so the exam may keep some of them at its new time.
        await ReleaseAsync(exam, ct);

        var unseated = await PlaceAsync(exam, offering, lecturerId, students, input.Date, input.StartTime, input.HallIds, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var dto = await GetDtoAsync(exam.Id, ct);
        await NotifyAsync(caller, dto, lecturerId, before.Rooms, $"CA exam moved: {dto.SubjectCode}",
            $"{dto.SubjectCode} CA exam for {dto.BatchName} moved from {When(before)} to {When(dto)}. {Rooms(dto)}", ct);
        return new ExamBookedDto(dto, unseated);
    }

    // ---------- Cancel ----------

    public async Task<ExamDto> CancelAsync(ExamCaller caller, Guid id, string reason, CancellationToken ct)
    {
        var exam = await db.ExamBookings.Include(e => e.Rooms).SingleOrDefaultAsync(e => e.Id == id, ct)
                   ?? throw new NotFoundException("CA exam", id);
        var offering = await LoadOfferingAsync(exam.OfferingId, ct);
        var lecturerId = await ResolveInvigilatorAsync(caller, offering, ct);
        EnsureChangeable(exam, "cancelled");

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // The rooms stay in exam_rooms as a record of the seating; a CANCELLED exam holds nothing.
        if (exam.SessionId is { } sessionId)
        {
            await sessions.DeleteExamSessionAsync(sessionId, ct);
        }

        exam.Status = ExamBookingStatus.Cancelled;
        exam.CancelReason = reason.Trim();
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var dto = await GetDtoAsync(exam.Id, ct);
        await NotifyAsync(caller, dto, lecturerId, [], $"CA exam cancelled: {dto.SubjectCode}",
            $"{dto.SubjectCode} CA exam for {dto.BatchName} on {When(dto)} is cancelled. Reason: {exam.CancelReason}", ct);
        return dto;
    }

    // ---------- Notices ----------

    /// <summary>Students open their timetable; staff open the exam. The person who made the change is not told.</summary>
    /// <param name="oldRooms">Rooms the exam no longer uses, whose managers should know too.</param>
    private async Task NotifyAsync(
        ExamCaller caller, ExamDto exam, Guid lecturerId, IReadOnlyList<ExamRoomDto> oldRooms,
        string title, string body, CancellationToken ct)
    {
        var students = await db.Users.Where(u => u.BatchId == exam.BatchId).Select(u => u.Id).ToListAsync(ct);

        var hallIds = exam.Rooms.Concat(oldRooms).Select(r => r.HallId).Distinct().ToList();
        var staff = await db.Halls
            .Where(h => hallIds.Contains(h.Id) && h.Building.ManagerId != null)
            .Select(h => h.Building.ManagerId!).ToListAsync(ct);
        staff.AddRange(await db.Lecturers
            .Where(l => l.Id == lecturerId && l.UserId != null).Select(l => l.UserId!).ToListAsync(ct));
        staff.AddRange(await db.UserRoles
            .Where(ur => db.Roles.Any(r => r.Id == ur.RoleId && r.Name == Roles.Coordinator))
            .Select(ur => ur.UserId).ToListAsync(ct));

        body = body.Length <= TextLimits.NoticeBody ? body : body[..(TextLimits.NoticeBody - 1)] + "…";
        await notifications.NotifyAsync(
            students, NotificationType.TimetableChange, title, body, "/timetable", caller.UserId, ct);
        await notifications.NotifyAsync(
            staff.Except(students), NotificationType.TimetableChange, title, body, $"/exams/{exam.Id}", caller.UserId, ct);
    }

    private static string When(ExamDto exam) => string.Create(CultureInfo.InvariantCulture,
        $"{exam.Date:ddd d MMM}, {exam.StartTime:HH:mm}–{exam.EndTime:HH:mm}");

    /// <summary>For example "Rooms by index number: Lab 01 (244001A–244040N), Lab 02 (244041O–244080B)."</summary>
    private static string Rooms(ExamDto exam) =>
        $"Rooms by index number: {string.Join(", ", exam.Rooms.Select(r => $"{r.HallName} ({r.FirstIndex}–{r.LastIndex})"))}.";

    // ---------- Read ----------

    /// <summary>Coordinators and admins see every exam; lecturers see exams of the offerings they teach.</summary>
    public async Task<PagedResult<ExamSummaryDto>> ListAsync(ExamCaller caller, ExamQuery query, CancellationToken ct)
    {
        var q = Visible(caller);
        if (query.SemesterId is { } semesterId) q = q.Where(e => e.Offering.SemesterId == semesterId);
        if (query.OfferingId is { } offeringId) q = q.Where(e => e.OfferingId == offeringId);
        if (query.Status is { } status) q = q.Where(e => e.Status == status);
        if (query.SearchPattern is { } p)
            q = q.Where(e => EF.Functions.ILike(e.Offering.Subject.Code, p) ||
                             EF.Functions.ILike(e.Offering.Subject.Name, p) ||
                             EF.Functions.ILike(e.Offering.Batch.Name, p));

        var page = await q.OrderByDescending(e => e.StartsAt)
            .Select(e => new
            {
                e.Id, e.OfferingId, e.Offering.Subject.Code, e.Offering.Subject.Name, BatchName = e.Offering.Batch.Name,
                e.StartsAt, e.EndsAt, e.DurationMinutes, e.VenueType,
                RoomCount = e.Rooms.Count, Seated = e.Rooms.Sum(r => r.StudentCount), e.Status,
            })
            .ToPagedAsync(query, ct);

        // Sri Lanka dates and times are worked out here, not in SQL.
        return new PagedResult<ExamSummaryDto>(
            page.Items.Select(e => new ExamSummaryDto(
                e.Id, e.OfferingId, e.Code, e.Name, e.BatchName,
                LocalDate(e.StartsAt), LocalTime(e.StartsAt), LocalTime(e.EndsAt),
                e.DurationMinutes, e.VenueType, e.RoomCount, e.Seated, e.Status)).ToList(),
            page.Page, page.PageSize, page.Total);
    }

    /// <summary>Also open to hall managers for exams in halls of buildings they manage.</summary>
    public async Task<ExamDto> GetAsync(ExamCaller caller, Guid id, CancellationToken ct)
    {
        var visible = await Visible(caller).AnyAsync(e => e.Id == id, ct) ||
                      (caller.IsHallManager && await db.ExamRooms.AnyAsync(
                          r => r.ExamBookingId == id && r.Hall.Building.ManagerId == caller.UserId, ct));

        // Someone else's exam answers 404, so its existence is not revealed.
        return visible ? await GetDtoAsync(id, ct) : throw new NotFoundException("CA exam", id);
    }

    // ---------- Booking ----------

    /// <summary>
    /// Checks the chosen rooms are free at the new time, seats the batch, books every room as a
    /// class of one one-off session (source EXAM) and saves the rooms with their index ranges.
    /// Runs inside the caller's transaction, after the booking lock; a new exam is added to the
    /// context here, because its classes refer to it.
    /// </summary>
    /// <returns>Names of students with no index number, who were not seated.</returns>
    private async Task<IReadOnlyList<string>> PlaceAsync(
        ExamBooking exam, OfferingFacts offering, Guid lecturerId, List<ExamStudent> students,
        DateOnly date, TimeOnly start, IReadOnlyList<Guid> hallIds, CancellationToken ct)
    {
        var request = await TimeRequestAsync(offering, lecturerId, students.Count, exam.DurationMinutes,
            exam.VenueType, exam.SeatMarginPercent, date, date, null, exam.Id, ct);

        var free = await finder.FreeRoomsAtAsync(request, date, start, ct)
                   ?? throw new ExamException(StatusCodes.Status409Conflict, "EXAM_CLASH", "Time not free",
                       $"{date:ddd d MMM yyyy} at {start:HH\\:mm} is no longer free for {offering.BatchName} " +
                       "and the lecturer, or is not a future teaching time. Search again.");

        var chosen = hallIds.Distinct().ToList();
        var freeById = free.ToDictionary(r => r.HallId);
        await EnsureRightVenueAsync(chosen, exam.VenueType, ct);

        var taken = chosen.Where(h => !freeById.ContainsKey(h)).ToList();
        if (taken.Count > 0)
        {
            var names = await db.Halls.Where(h => taken.Contains(h.Id)).Select(h => h.Name).ToListAsync(ct);
            throw new ExamException(StatusCodes.Status409Conflict, "EXAM_CLASH", "Room taken",
                $"{string.Join(", ", names.Order())} {(names.Count == 1 ? "is" : "are")} no longer free then. Search again.");
        }

        // Largest first, the order the planner shows them and fills them.
        var rooms = chosen
            .Select(h => freeById[h])
            .Select(r => new ExamRoomPick(r.HallId, r.Name, r.BuildingId, r.BuildingName, r.Capacity,
                ExamRoomChooser.UsableSeats(r.Capacity, exam.SeatMarginPercent)))
            .OrderByDescending(r => r.UsableSeats)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var seatable = students.Count(s => !string.IsNullOrWhiteSpace(s.IndexNumber));
        if (rooms.Sum(r => r.UsableSeats) < seatable)
        {
            throw new ExamException(StatusCodes.Status400BadRequest, "NOT_ENOUGH_SEATS", "Not enough seats",
                $"These rooms seat {rooms.Sum(r => r.UsableSeats)}, but {seatable} students need a seat.");
        }

        var plan = ExamSeating.Seat(students, SeatingRooms(rooms));
        var first = plan.Rooms[0];
        var end = start.AddMinutes(exam.DurationMinutes);

        exam.StartsAt = SriLankaTime.ToUtc(date, start);
        exam.EndsAt = SriLankaTime.ToUtc(date, end);
        if (db.Entry(exam).State == EntityState.Detached)
        {
            db.ExamBookings.Add(exam);
        }

        var outcome = await sessions.CreateAsync(new SessionRequest(
            offering.Id, lecturerId, first.HallId, date.DayOfWeek, start, end,
            // Lectures must last 1 or 2 hours, so a hall exam is saved as a tutorial-type class.
            exam.VenueType == HallType.ComputerLab ? SessionType.Lab : SessionType.Tutorial,
            Recurrence.Once, date, false, null), ct);

        if (outcome.Saved is not { } saved)
        {
            throw new ExamException(StatusCodes.Status409Conflict, "EXAM_CLASH", "Timetable clash",
                outcome.Clashes?.HardClashes.FirstOrDefault()?.Message ?? "The time is no longer free. Search again.");
        }

        var session = await db.Sessions.Include(s => s.Occurrences).SingleAsync(s => s.Id == saved.Session.Id, ct);
        session.Source = SessionSource.Exam;
        exam.SessionId = session.Id;

        // Tag the first room's class with the exam before adding the others: the lecturer and
        // batch clash rules only let classes of the same exam overlap.
        var firstClass = session.Occurrences.Single();
        firstClass.ExamBookingId = exam.Id;
        await db.SaveChangesAsync(ct);

        var classByHall = new Dictionary<Guid, Guid> { [first.HallId] = firstClass.Id };
        foreach (var room in plan.Rooms.Where(r => r.HallId != first.HallId))
        {
            var roomClass = new Domain.Timetable.Occurrence
            {
                SessionId = session.Id,
                Date = firstClass.Date,
                StartsAt = firstClass.StartsAt,
                EndsAt = firstClass.EndsAt,
                HallId = room.HallId,
                LecturerId = firstClass.LecturerId,
                BatchId = firstClass.BatchId,
                GroupNumber = firstClass.GroupNumber,
                IsOnline = false,
                ExamBookingId = exam.Id,
            };
            db.Occurrences.Add(roomClass);
            classByHall[room.HallId] = roomClass.Id;
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation })
        {
            // Another class took one of the rooms after the check above.
            throw new ExamException(StatusCodes.Status409Conflict, "EXAM_CLASH", "Room taken",
                "One of the rooms was booked by someone else just now. Search again.");
        }

        foreach (var room in plan.Rooms)
        {
            exam.Rooms.Add(new ExamRoom
            {
                HallId = room.HallId,
                OccurrenceId = classByHall[room.HallId],
                FirstIndex = room.FirstIndex,
                LastIndex = room.LastIndex,
                StudentCount = room.StudentCount,
                Capacity = room.Capacity,
            });
        }

        return plan.Unseated.Select(s => s.Name).ToList();
    }

    /// <summary>Frees the exam's class and rooms (when moving it).</summary>
    private async Task ReleaseAsync(ExamBooking exam, CancellationToken ct)
    {
        if (exam.SessionId is { } sessionId)
        {
            await sessions.DeleteExamSessionAsync(sessionId, ct);
            exam.SessionId = null;
        }

        db.ExamRooms.RemoveRange(exam.Rooms);
        exam.Rooms.Clear();
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Exam bookings take turns, so two cannot take the same room at once.</summary>
    private Task LockBookingsAsync(CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({BookingLockKey})", ct);

    private async Task<ExamTimeRequest> TimeRequestAsync(
        OfferingFacts offering, Guid lecturerId, int students, int minutes, HallType venue, int margin,
        DateOnly from, DateOnly to, IReadOnlyList<DayOfWeek>? days, Guid? examId, CancellationToken ct)
    {
        var rangeFrom = SriLankaTime.ToUtc(from, TimeOnly.MinValue);
        var rangeTo = SriLankaTime.ToUtc(to.AddDays(1), TimeOnly.MinValue);

        // Other live exams in the dates searched (not this one, when it is being moved).
        var others = await db.ExamBookings.AsNoTracking()
            .Where(e => e.Status == ExamBookingStatus.Scheduled && (examId == null || e.Id != examId) &&
                        e.StartsAt < rangeTo && e.EndsAt > rangeFrom)
            .Select(e => new { e.StartsAt, e.Offering.BatchId })
            .ToListAsync(ct);

        var ownOccurrences = examId is null
            ? []
            : await db.ExamRooms.Where(r => r.ExamBookingId == examId && r.OccurrenceId != null)
                .Select(r => r.OccurrenceId!.Value).ToListAsync(ct);

        return new ExamTimeRequest
        {
            SemesterId = offering.SemesterId,
            BatchId = offering.BatchId,
            LecturerId = lecturerId,
            Students = students,
            Duration = TimeSpan.FromMinutes(minutes),
            Venue = venue == HallType.ComputerLab ? ExamVenue.ComputerLabs : ExamVenue.LectureHalls,
            From = from,
            To = to,
            Days = days,
            SeatMarginPercent = margin,
            OtherExamDates = others.Where(e => e.BatchId == offering.BatchId).Select(e => LocalDate(e.StartsAt)).ToHashSet(),
            ExcludedOccurrenceIds = ownOccurrences,
        };
    }

    // ---------- Rules ----------

    /// <summary>
    /// TEMPORARY CanScheduleExam rule until Member 1 adds it: a lecturer allocated to the
    /// offering invigilates their own exam; a coordinator may schedule any exam, invigilated by
    /// the offering's main lecturer.
    /// </summary>
    private async Task<Guid> ResolveInvigilatorAsync(ExamCaller caller, OfferingFacts offering, CancellationToken ct)
    {
        if (caller.IsLecturer)
        {
            var lecturerId = await db.Lecturers.Where(l => l.UserId == caller.UserId)
                .Select(l => (Guid?)l.Id).FirstOrDefaultAsync(ct);

            if (lecturerId is { } id && await db.Allocations.AnyAsync(a => a.OfferingId == offering.Id && a.LecturerId == id, ct))
            {
                return id;
            }
        }

        if (caller.IsCoordinator)
        {
            return await db.Allocations
                       .Where(a => a.OfferingId == offering.Id)
                       .OrderBy(a => a.Role == AllocationRole.Main ? 0 : 1)
                       .Select(a => (Guid?)a.LecturerId)
                       .FirstOrDefaultAsync(ct)
                   ?? throw new ExamException(StatusCodes.Status400BadRequest, "NO_LECTURER", "No lecturer",
                       $"No lecturer is allocated to {offering.SubjectCode} for {offering.BatchName}, so nobody can invigilate.");
        }

        throw new ForbiddenException("NOT_ALLOCATED", "Not your subject",
            $"Only a lecturer allocated to {offering.SubjectCode} for {offering.BatchName}, or a coordinator, can schedule its CA exams.");
    }

    /// <returns>How many students have an index number.</returns>
    private static int EnsureSeatable(List<ExamStudent> students, OfferingFacts offering)
    {
        if (students.Count == 0)
        {
            throw new ExamException(StatusCodes.Status400BadRequest, "NO_STUDENTS", "No students",
                $"{offering.BatchName} has no student accounts, so there is nobody to seat.");
        }

        var seatable = students.Count(s => !string.IsNullOrWhiteSpace(s.IndexNumber));
        if (seatable == 0)
        {
            throw new ExamException(StatusCodes.Status400BadRequest, "MISSING_INDEX_NUMBERS", "No index numbers",
                $"None of the {students.Count} students of {offering.BatchName} has an index number yet.");
        }

        return seatable;
    }

    private async Task EnsureEnoughSeatsAsync(HallType venue, int margin, int students, CancellationToken ct)
    {
        var capacities = await db.Halls.Where(h => h.HallType == venue).Select(h => h.Capacity).ToListAsync(ct);
        var seats = capacities.Sum(c => ExamRoomChooser.UsableSeats(c, margin));

        if (seats < students)
        {
            throw new ExamException(StatusCodes.Status400BadRequest, "NOT_ENOUGH_SEATS", "Not enough seats",
                $"All the {(venue == HallType.ComputerLab ? "IT labs" : "lecture halls")} together seat {seats}, " +
                $"but {students} students need a seat. Try the other venue type or a smaller seat margin.");
        }
    }

    private async Task EnsureRightVenueAsync(List<Guid> hallIds, HallType venue, CancellationToken ct)
    {
        var halls = await db.Halls.Where(h => hallIds.Contains(h.Id)).Select(h => new { h.Name, h.HallType }).ToListAsync(ct);
        var wrong = halls.Where(h => h.HallType != venue).Select(h => h.Name).Order().ToList();

        if (halls.Count != hallIds.Count || wrong.Count > 0)
        {
            throw new ExamException(StatusCodes.Status400BadRequest, "WRONG_VENUE", "Wrong rooms",
                wrong.Count > 0
                    ? $"{string.Join(", ", wrong)} {(wrong.Count == 1 ? "is not" : "are not")} " +
                      $"{(venue == HallType.ComputerLab ? "an IT lab" : "a lecture hall")}."
                    : "One of the rooms does not exist.");
        }
    }

    private void EnsureChangeable(ExamBooking exam, string action)
    {
        if (exam.Status != ExamBookingStatus.Scheduled)
        {
            throw new ExamException(StatusCodes.Status409Conflict, "INVALID_STATUS", "Exam cannot change",
                $"This exam is {exam.Status.ToString().ToUpperInvariant()} and cannot be {action}.");
        }

        if (exam.StartsAt <= clock.GetUtcNow())
        {
            throw new ExamException(StatusCodes.Status409Conflict, "EXAM_STARTED", "Exam has started",
                $"An exam that has already started cannot be {action}.");
        }
    }

    private static void EnsureOpen(OfferingFacts offering)
    {
        if (offering.SemesterStatus == SemesterStatus.Closed)
        {
            throw new ExamException(StatusCodes.Status409Conflict, "SEMESTER_CLOSED", "Semester is closed",
                "CA exams cannot be scheduled in a CLOSED semester.");
        }
    }

    // ---------- Helpers ----------

    private sealed record OfferingFacts(
        Guid Id, Guid SemesterId, SemesterStatus SemesterStatus, Guid BatchId, string SubjectCode, string BatchName);

    private async Task<OfferingFacts> LoadOfferingAsync(Guid offeringId, CancellationToken ct) =>
        await db.Offerings.AsNoTracking()
            .Where(o => o.Id == offeringId)
            .Select(o => new OfferingFacts(o.Id, o.SemesterId, o.Semester.Status, o.BatchId, o.Subject.Code, o.Batch.Name))
            .FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Offering", offeringId);

    /// <summary>Everyone placed in the batch who can still sign in: students and student representatives.</summary>
    private Task<List<ExamStudent>> StudentsAsync(Guid batchId, CancellationToken ct) =>
        db.Users.AsNoTracking()
            .Where(u => u.BatchId == batchId && u.DeactivatedAt == null)
            .Select(u => new ExamStudent(u.Id, u.FullName, u.IndexNumber))
            .ToListAsync(ct);

    private IQueryable<ExamBooking> Visible(ExamCaller caller)
    {
        var q = db.ExamBookings.AsNoTracking();
        if (caller.IsCoordinator || caller.IsAdmin)
        {
            return q;
        }

        if (caller.IsLecturer)
        {
            return q.Where(e => e.RequestedByUserId == caller.UserId ||
                                db.Allocations.Any(a => a.OfferingId == e.OfferingId && a.Lecturer.UserId == caller.UserId));
        }

        return q.Where(_ => false);
    }

    private Task<Dictionary<Guid, string>> BuildingNamesAsync(CancellationToken ct) =>
        db.Halls.AsNoTracking()
            .Select(h => new { h.Id, BuildingName = h.Building.Name })
            .ToDictionaryAsync(h => h.Id, h => h.BuildingName, ct);

    private static List<SeatingRoom> SeatingRooms(IEnumerable<ExamRoomPick> rooms) =>
        rooms.Select(r => new SeatingRoom(r.HallId, r.Capacity, r.UsableSeats)).ToList();

    private static ExamRoomDto RoomDto(ExamRoomPick room, SeatingPlan plan, Dictionary<Guid, string> buildings)
    {
        var seated = plan.Rooms.FirstOrDefault(s => s.HallId == room.HallId);
        return new ExamRoomDto(
            room.HallId, room.Name, buildings.GetValueOrDefault(room.HallId, room.BuildingName),
            room.Capacity, room.UsableSeats, seated?.FirstIndex, seated?.LastIndex, seated?.StudentCount ?? 0);
    }

    private async Task<ExamDto> GetDtoAsync(Guid id, CancellationToken ct)
    {
        var e = await db.ExamBookings.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id, x.OfferingId, x.Offering.SemesterId, SubjectCode = x.Offering.Subject.Code,
                SubjectName = x.Offering.Subject.Name, x.Offering.BatchId, BatchName = x.Offering.Batch.Name,
                x.StartsAt, x.EndsAt, x.DurationMinutes, x.VenueType, x.SeatMarginPercent, x.Status, x.CancelReason,
                x.CreatedAt,
                Rooms = x.Rooms.Select(r => new
                {
                    r.HallId, HallName = r.Hall.Name, BuildingName = r.Hall.Building.Name, r.Capacity,
                    r.FirstIndex, r.LastIndex, r.StudentCount,
                }).ToList(),
            })
            .SingleOrDefaultAsync(ct) ?? throw new NotFoundException("CA exam", id);

        var missing = await db.Users.CountAsync(u => u.BatchId == e.BatchId && u.IndexNumber == null && u.DeactivatedAt == null, ct);

        var rooms = e.Rooms
            .OrderBy(r => r.FirstIndex, StringComparer.Ordinal)
            .Select(r => new ExamRoomDto(
                r.HallId, r.HallName, r.BuildingName, r.Capacity,
                ExamRoomChooser.UsableSeats(r.Capacity, e.SeatMarginPercent),
                r.FirstIndex, r.LastIndex, r.StudentCount))
            .ToList();

        return new ExamDto(
            e.Id, e.OfferingId, e.SemesterId, e.SubjectCode, e.SubjectName, e.BatchId, e.BatchName,
            LocalDate(e.StartsAt), LocalTime(e.StartsAt), LocalTime(e.EndsAt), e.StartsAt, e.EndsAt,
            e.DurationMinutes, e.VenueType, e.SeatMarginPercent, e.Status, e.CancelReason,
            rooms.Sum(r => r.StudentCount), rooms.Sum(r => r.UsableSeats), missing, rooms, e.CreatedAt);
    }

    private static DateOnly LocalDate(DateTimeOffset instant) => DateOnly.FromDateTime(SriLankaTime.ToLocal(instant));

    private static TimeOnly LocalTime(DateTimeOffset instant) => TimeOnly.FromDateTime(SriLankaTime.ToLocal(instant));
}
