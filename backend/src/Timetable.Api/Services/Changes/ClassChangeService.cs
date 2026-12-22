using System.Globalization;
using System.Linq.Expressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Changes;
using Timetable.Api.Contracts.Timetable;
using Timetable.Api.Data;
using Timetable.Api.Data.Conventions;
using Timetable.Api.Domain.Changes;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Domain.Notifications;
using Timetable.Api.Services.Academic;
using Timetable.Api.Services.Notifications;
using Timetable.Api.Services.Requests;
using Timetable.Api.Services.Timetable;
using Timetable.Application.Timetable.Clashes;
using Timetable.Domain.Timetable;
using OccurrenceRow = Timetable.Api.Domain.Timetable.Occurrence;

namespace Timetable.Api.Services.Changes;

/// <summary>Either saved, or refused because of clashes (with other times to try).</summary>
public sealed record ClassChangeOutcome(
    ClassChangeResultDto? Saved, ClashCheckDto? Clashes, IReadOnlyList<FreeSlotDto> Suggestions);

/// <summary>
/// Cancels, reschedules or relocates one dated class (Member 5; AD-03, SD-03).
/// The weekly session is not touched. Every change is kept in session_changes, uses the same
/// clash check as the timetable, and tells the people affected.
/// </summary>
public sealed class ClassChangeService(
    ApplicationDbContext db,
    IClashService clashes,
    FreeSlotService freeSlots,
    AcademicCalendar calendar,
    INotificationService notifications,
    UserManager<ApplicationUser> users,
    TimeProvider clock)
{
    /// <summary>How many days ahead free times are suggested for a moved class.</summary>
    private const int SuggestionDays = 14;

    /// <summary>How many free times are suggested.</summary>
    private const int SuggestionLimit = 5;

    public async Task<ClassChangeResultDto> CancelAsync(
        Caller caller, Guid occurrenceId, CancelClassRequest input, CancellationToken ct)
    {
        var occurrence = await LoadAsync(occurrenceId, ct);
        EnsureOwnsClass(caller, occurrence);
        await EnsureChangeableAsync(occurrence, ct);

        var change = StartChange(caller, occurrence, SessionChangeType.Cancel, input.Reason);
        occurrence.Status = OccurrenceStatus.Cancelled;
        db.SessionChanges.Add(change);
        await db.SaveChangesAsync(ct);

        await NotifyAsync(caller, occurrence, change, ct);
        return new ClassChangeResultDto(await GetDtoAsync(change.Id, ct), []);
    }

    public async Task<ClassChangeOutcome> RescheduleAsync(
        Caller caller, Guid occurrenceId, RescheduleClassRequest input, CancellationToken ct)
    {
        var occurrence = await LoadAsync(occurrenceId, ct);
        EnsureOwnsClass(caller, occurrence);
        await EnsureChangeableAsync(occurrence, ct);

        return await MoveAsync(
            caller, occurrence, input.Date, input.StartTime, input.EndTime,
            input.HallId ?? occurrence.HallId, input.Reason, ct);
    }

    /// <summary>Hall managers may also move a class out of a hall in a building they manage.</summary>
    public async Task<ClassChangeOutcome> RelocateAsync(
        Caller caller, Guid occurrenceId, RelocateClassRequest input, CancellationToken ct)
    {
        var occurrence = await LoadAsync(occurrenceId, ct);
        var managesHall = caller.Roles.Contains(Roles.HallManager)
                          && occurrence.Hall.Building.ManagerId == caller.UserId;
        if (!managesHall)
        {
            EnsureOwnsClass(caller, occurrence);
        }

        await EnsureChangeableAsync(occurrence, ct);

        var start = TimeOnly.FromDateTime(SriLankaTime.ToLocal(occurrence.StartsAt));
        var end = TimeOnly.FromDateTime(SriLankaTime.ToLocal(occurrence.EndsAt));
        return await MoveAsync(caller, occurrence, occurrence.Date, start, end, input.HallId, input.Reason, ct);
    }

    public Task<PagedResult<SessionChangeDto>> ListAsync(Caller caller, SessionChangeQuery query, CancellationToken ct)
    {
        var q = db.SessionChanges.AsNoTracking();

        // Coordinators and admins see everything; others see their own classes, batch or halls.
        if (!caller.IsApprover)
        {
            var userId = caller.UserId;
            var myBatch = db.Users.Where(u => u.Id == userId).Select(u => u.BatchId);
            q = q.Where(c =>
                c.Occurrence.Lecturer.UserId == userId
                || myBatch.Contains(c.Occurrence.BatchId)
                || c.PreviousHall.Building.ManagerId == userId
                || (c.NewHall != null && c.NewHall.Building.ManagerId == userId));
        }

        if (query.OccurrenceId is { } occurrenceId) q = q.Where(c => c.OccurrenceId == occurrenceId);
        if (query.BatchId is { } batchId) q = q.Where(c => c.Occurrence.BatchId == batchId);
        if (query.From is { } from) q = q.Where(c => c.PreviousDate >= from);
        if (query.To is { } to) q = q.Where(c => c.PreviousDate <= to);

        return q.OrderByDescending(c => c.Id).Select(ToDto(db)).ToPagedAsync(query, ct);
    }

    // ---------- Moving ----------

    private async Task<ClassChangeOutcome> MoveAsync(
        Caller caller, OccurrenceRow occurrence, DateOnly date, TimeOnly start, TimeOnly end,
        Guid hallId, string reason, CancellationToken ct)
    {
        var offering = occurrence.Session.Offering;
        var startsAt = SriLankaTime.ToUtc(date, start);
        var endsAt = SriLankaTime.ToUtc(date, end);
        var timeChanged = startsAt != occurrence.StartsAt || endsAt != occurrence.EndsAt;

        if (!timeChanged && hallId == occurrence.HallId)
        {
            throw new RequestException(StatusCodes.Status400BadRequest, "NO_CHANGE", "Nothing to change",
                "The class is already at that time in that hall.");
        }

        if (timeChanged)
        {
            await EnsureNewTimeAllowedAsync(occurrence, date, start, end, startsAt, ct);
        }

        var result = await clashes.CheckAsync(new ClashCheckRequest(
        [
            new ProposedClass
            {
                SubjectCode = offering.Subject.Code,
                HallId = hallId,
                LecturerId = occurrence.LecturerId,
                BatchId = occurrence.BatchId,
                StartsAt = startsAt,
                EndsAt = endsAt,
                ExpectedStudents = offering.ExpectedStudents,
                GroupNumber = occurrence.GroupNumber,
                IsOnline = occurrence.IsOnline,
                OccurrenceId = occurrence.Id, // never clashes with its own old slot
                ExamBookingId = occurrence.ExamBookingId, // nor with the other rooms of its exam
            },
        ]), ct);

        var warnings = result.Warnings
            .Select(w => new ClashItemDto(NameCase.ToSnakeCase(w.Type.ToString()).ToUpperInvariant(), w.Message, date))
            .ToList();

        if (result.HasHardClashes)
        {
            var hard = result.HardClashes.Select(c => new ClashItemDto(c.Code, c.Message, date)).ToList();
            var suggestions = timeChanged
                ? await SuggestAsync(occurrence, date, end - start, hallId, ct)
                : [];
            return new ClassChangeOutcome(null, new ClashCheckDto(true, 1, hard, warnings), suggestions);
        }

        var change = StartChange(
            caller, occurrence, timeChanged ? SessionChangeType.Reschedule : SessionChangeType.Relocate, reason);
        change.NewDate = date;
        change.NewStartTime = start;
        change.NewEndTime = end;
        change.NewHallId = hallId;

        occurrence.Date = date;
        occurrence.StartsAt = startsAt;
        occurrence.EndsAt = endsAt;
        occurrence.HallId = hallId;
        occurrence.Status = OccurrenceStatus.Moved;
        db.SessionChanges.Add(change);
        await db.SaveChangesAsync(ct);

        await NotifyAsync(caller, occurrence, change, ct);
        return new ClassChangeOutcome(new ClassChangeResultDto(await GetDtoAsync(change.Id, ct), warnings), null, []);
    }

    private async Task EnsureNewTimeAllowedAsync(
        OccurrenceRow occurrence, DateOnly date, TimeOnly start, TimeOnly end, DateTimeOffset startsAt,
        CancellationToken ct)
    {
        if (startsAt <= clock.GetUtcNow())
        {
            throw new RequestException(StatusCodes.Status400BadRequest, "IN_THE_PAST", "Time has passed",
                "Choose a time in the future.");
        }

        if (!await calendar.IsTeachingDayAsync(occurrence.Session.Offering.SemesterId, date, ct))
        {
            throw new RequestException(StatusCodes.Status400BadRequest, "NOT_A_TEACHING_DAY", "Not a teaching day",
                $"{date.ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture)} is not a teaching day of this semester.");
        }

        // The timetable's own rules: teaching days and hours, lunch, Union Hour, lecture length.
        var problems = Session.FindProblems(
            date.DayOfWeek, start, end, occurrence.Session.SessionType, Recurrence.Once, date, occurrence.GroupNumber);
        foreach (var (_, message) in problems)
        {
            throw new RequestException(StatusCodes.Status400BadRequest, "INVALID_TIME", "Time not allowed", message);
        }
    }

    /// <summary>Times in the next <see cref="SuggestionDays"/> days when the batch, the lecturer and the hall are free.</summary>
    private async Task<IReadOnlyList<FreeSlotDto>> SuggestAsync(
        OccurrenceRow occurrence, DateOnly from, TimeSpan length, Guid hallId, CancellationToken ct)
    {
        try
        {
            return await freeSlots.FindAsync(new FreeSlotQuery
            {
                OfferingId = occurrence.Session.OfferingId,
                LecturerId = occurrence.LecturerId,
                Minutes = (int)length.TotalMinutes,
                SessionType = occurrence.Session.SessionType,
                Recurrence = Recurrence.Once,
                GroupNumber = occurrence.GroupNumber,
                HallId = hallId,
                IsOnline = occurrence.IsOnline,
                From = from,
                To = from.AddDays(SuggestionDays - 1),
                Limit = SuggestionLimit,
            }, ct);
        }
        catch (Exception ex) when (ex is ApiException or ArgumentException)
        {
            // Suggestions are a bonus; the clash itself must still be reported.
            return [];
        }
    }

    // ---------- Rules ----------

    private static void EnsureOwnsClass(Caller caller, OccurrenceRow occurrence)
    {
        var ownClass = caller.Roles.Contains(Roles.Lecturer) && occurrence.Lecturer.UserId == caller.UserId;
        if (!caller.IsApprover && !ownClass)
        {
            throw new RequestException(StatusCodes.Status403Forbidden, "NOT_YOUR_CLASS", "Not your class",
                "Only the coordinator or the lecturer who teaches this class can change it.");
        }
    }

    private async Task EnsureChangeableAsync(OccurrenceRow occurrence, CancellationToken ct)
    {
        await AcademicGuards.EnsureSemesterOpenAsync(db, occurrence.Session.Offering.SemesterId, ct);

        if (occurrence.Status == OccurrenceStatus.Cancelled)
        {
            throw new RequestException(StatusCodes.Status409Conflict, "INVALID_STATUS", "Class is cancelled",
                "This class is already cancelled. Request a makeup class instead.");
        }

        if (occurrence.StartsAt <= clock.GetUtcNow())
        {
            throw new RequestException(StatusCodes.Status409Conflict, "ALREADY_STARTED", "Class has started",
                "A class that has started or passed cannot be changed.");
        }
    }

    // ---------- Helpers ----------

    private async Task<OccurrenceRow> LoadAsync(Guid id, CancellationToken ct) =>
        await db.Occurrences
            .Include(o => o.Session).ThenInclude(s => s.Offering).ThenInclude(o => o.Subject)
            .Include(o => o.Lecturer)
            .Include(o => o.Hall).ThenInclude(h => h.Building)
            .Include(o => o.Batch)
            .SingleOrDefaultAsync(o => o.Id == id, ct)
        ?? throw new NotFoundException("Class", id);

    /// <summary>Records where the class is now, before it is changed.</summary>
    private static SessionChange StartChange(
        Caller caller, OccurrenceRow occurrence, SessionChangeType type, string reason) => new()
        {
            OccurrenceId = occurrence.Id,
            Type = type,
            Reason = reason.Trim(),
            ChangedByUserId = caller.UserId,
            PreviousDate = occurrence.Date,
            PreviousStartTime = TimeOnly.FromDateTime(SriLankaTime.ToLocal(occurrence.StartsAt)),
            PreviousEndTime = TimeOnly.FromDateTime(SriLankaTime.ToLocal(occurrence.EndsAt)),
            PreviousHallId = occurrence.HallId,
        };

    /// <summary>
    /// Tells the lecturer, the batch and the managers of the halls involved; coordinators too
    /// when someone else made the change. The person who made it is not told.
    /// </summary>
    private async Task NotifyAsync(Caller caller, OccurrenceRow occurrence, SessionChange change, CancellationToken ct)
    {
        var dto = await GetDtoAsync(change.Id, ct);

        var recipients = await db.Users.Where(u => u.BatchId == occurrence.BatchId).Select(u => u.Id).ToListAsync(ct);
        recipients.AddRange(await db.Halls
            .Where(h => (h.Id == change.PreviousHallId || h.Id == change.NewHallId) && h.Building.ManagerId != null)
            .Select(h => h.Building.ManagerId!)
            .ToListAsync(ct));
        if (occurrence.Lecturer.UserId is { } lecturerUserId)
        {
            recipients.Add(lecturerUserId);
        }

        if (!caller.IsApprover)
        {
            recipients.AddRange((await users.GetUsersInRoleAsync(Roles.Coordinator)).Select(u => u.Id));
        }

        static string When(DateOnly date, TimeOnly time) =>
            $"{date.ToString("ddd d MMM", CultureInfo.InvariantCulture)}, {time.ToString("HH:mm", CultureInfo.InvariantCulture)}";

        var before = When(dto.PreviousDate, dto.PreviousStartTime);
        var (title, body) = change.Type switch
        {
            SessionChangeType.Cancel => (
                $"{dto.SubjectCode} class cancelled",
                $"{dto.SubjectCode} for {dto.BatchName} on {before} is cancelled."),
            SessionChangeType.Relocate => (
                $"{dto.SubjectCode} moved to {dto.NewHallName}",
                $"{dto.SubjectCode} for {dto.BatchName} on {before} moved from {dto.PreviousHallName} to {dto.NewHallName}."),
            _ => (
                $"{dto.SubjectCode} class rescheduled",
                $"{dto.SubjectCode} for {dto.BatchName} moved from {before}, {dto.PreviousHallName} " +
                $"to {When(dto.NewDate!.Value, dto.NewStartTime!.Value)}, {dto.NewHallName}."),
        };

        await notifications.NotifyAsync(
            recipients, NotificationType.TimetableChange, title, $"{body} Reason: {change.Reason}",
            "/timetable", caller.UserId, ct);
    }

    private Task<SessionChangeDto> GetDtoAsync(Guid id, CancellationToken ct) =>
        db.SessionChanges.AsNoTracking().Where(c => c.Id == id).Select(ToDto(db)).SingleAsync(ct);

    private static Expression<Func<SessionChange, SessionChangeDto>> ToDto(ApplicationDbContext db) =>
        c => new SessionChangeDto(
            c.Id,
            c.OccurrenceId,
            c.Type,
            c.Occurrence.Session.Offering.Subject.Code,
            c.Occurrence.Session.Offering.Subject.Name,
            c.Occurrence.BatchId,
            c.Occurrence.Batch.Name,
            (c.Occurrence.Lecturer.Title + " " + c.Occurrence.Lecturer.FullName).Trim(),
            c.PreviousDate,
            c.PreviousStartTime,
            c.PreviousEndTime,
            c.PreviousHall.Name,
            c.NewDate,
            c.NewStartTime,
            c.NewEndTime,
            c.NewHall != null ? c.NewHall.Name : null,
            c.Reason,
            db.Users.Where(u => u.Id == c.ChangedByUserId).Select(u => u.FullName).FirstOrDefault() ?? "",
            c.CreatedAt);
}
