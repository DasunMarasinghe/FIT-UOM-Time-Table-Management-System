using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Common.Errors;
using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Requests;
using Timetable.Api.Contracts.Timetable;
using Timetable.Api.Data;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Domain.Notifications;
using Timetable.Api.Domain.Requests;
using Timetable.Api.Services.Notifications;
using Timetable.Api.Services.Timetable;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Services.Requests;

/// <summary>Who is calling: the Identity user id and the roles in their token.</summary>
public sealed record Caller(string UserId, IReadOnlySet<string> Roles)
{
    public bool IsApprover => Roles.Contains(Domain.Identity.Roles.Coordinator) || Roles.Contains(Domain.Identity.Roles.Admin);
}

public sealed class RequestException(int status, string code, string title, string detail)
    : ApiException(status, code, title, detail);

/// <summary>
/// Extra, makeup and revision class requests and their approval workflow (Member 5; FR-25,
/// AD-02, SD-02). On the final approval the class is booked through Member 3's SessionService
/// as a one-off session, so the same clash rules and dated classes apply as for the timetable.
/// </summary>
public sealed class ClassRequestService(
    ApplicationDbContext db,
    SessionService sessions,
    INotificationService notifications,
    UserManager<ApplicationUser> users,
    IConfiguration configuration)
{
    /// <summary>"ClassRequests:RequiredApprovals" (default 1): approvals needed before booking.</summary>
    private int RequiredApprovals => Math.Clamp(configuration.GetValue("ClassRequests:RequiredApprovals", 1), 1, 5);

    // ---------- Submit ----------

    public async Task<ClassRequestResultDto> SubmitAsync(Caller caller, SubmitClassRequest input, CancellationToken ct)
    {
        var offering = await db.Offerings.AsNoTracking()
            .Where(o => o.Id == input.OfferingId)
            .Select(o => new { o.Id, o.BatchId })
            .SingleAsync(ct); // existence checked by the validator

        var lecturerId = await ResolveLecturerAsync(caller, input.Type, offering.Id, offering.BatchId, ct);

        if (input.Type == ClassRequestType.Makeup)
        {
            await EnsureReplacesCancelledClassAsync(input.ReplacesOccurrenceId!.Value, offering.Id, ct);
        }

        var request = new ClassRequest
        {
            Type = input.Type,
            RequestedByUserId = caller.UserId,
            OfferingId = offering.Id,
            LecturerId = lecturerId,
            HallId = input.HallId,
            Date = input.Date,
            StartTime = input.StartTime,
            EndTime = input.EndTime,
            IsOnline = input.IsOnline,
            GroupNumber = input.GroupNumber,
            Purpose = input.Purpose.Trim(),
            Participants = input.Participants,
            ReplacesOccurrenceId = input.ReplacesOccurrenceId,
            RequiredApprovals = RequiredApprovals,
        };

        // Warn early (AD-02 "check request details"); the deciding check is at final approval.
        var check = await PreviewAsync(request, ct);

        db.ClassRequests.Add(request);
        await db.SaveChangesAsync(ct);

        await notifications.NotifyAsync(
            await ApproverIdsAsync(request.RequestedByUserId), NotificationType.RequestDecision,
            $"New {Describe(request.Type)} request",
            await SummaryAsync(request.Id, ct) + $" Purpose: {request.Purpose}",
            Link(request.Id), caller.UserId, ct);

        return new ClassRequestResultDto(await GetDtoAsync(request.Id, ct), check);
    }

    // ---------- Decisions ----------

    public async Task<ClassRequestResultDto> ApproveAsync(Caller caller, Guid id, ApproveRequest input, CancellationToken ct)
    {
        var request = await LoadAsync(id, ct);
        EnsureNotOwnRequest(caller, request);
        EnsureStatus(request, ClassRequestStatus.Pending, "approved");

        if (await db.ApprovalRecords.AnyAsync(a => a.ClassRequestId == id && a.Round == request.Round
                                                   && a.ApproverUserId == caller.UserId, ct))
        {
            throw new RequestException(StatusCodes.Status409Conflict, "ALREADY_DECIDED", "Already decided",
                "You have already approved this request. Another approver must give the next approval.");
        }

        request.ApprovalsGiven++;
        db.ApprovalRecords.Add(new ApprovalRecord
        {
            ClassRequestId = id,
            Round = request.Round,
            Step = request.ApprovalsGiven,
            ApproverUserId = caller.UserId,
            Decision = ApprovalDecision.Approved,
            Comment = string.IsNullOrWhiteSpace(input.Comment) ? null : input.Comment.Trim(),
        });
        request.DecisionComment = string.IsNullOrWhiteSpace(input.Comment) ? request.DecisionComment : input.Comment.Trim();

        if (request.ApprovalsGiven < request.RequiredApprovals)
        {
            await db.SaveChangesAsync(ct);
            await notifications.NotifyAsync(
                await ApproverIdsAsync(request.RequestedByUserId), NotificationType.RequestDecision,
                "Class request needs another approval",
                await SummaryAsync(id, ct) + $" Approvals: {request.ApprovalsGiven} of {request.RequiredApprovals}.",
                Link(id), caller.UserId, ct);
            return new ClassRequestResultDto(await GetDtoAsync(id, ct), null);
        }

        return await BookAsync(caller, request, ct);
    }

    public async Task<ClassRequestDto> RejectAsync(Caller caller, Guid id, RejectRequest input, CancellationToken ct)
    {
        var request = await LoadAsync(id, ct);
        EnsureNotOwnRequest(caller, request);
        EnsureStatus(request, ClassRequestStatus.Pending, "rejected");

        db.ApprovalRecords.Add(new ApprovalRecord
        {
            ClassRequestId = id,
            Round = request.Round,
            Step = request.ApprovalsGiven + 1,
            ApproverUserId = caller.UserId,
            Decision = ApprovalDecision.Rejected,
            Comment = input.Reason.Trim(),
        });
        request.Status = ClassRequestStatus.Rejected;
        request.DecisionComment = input.Reason.Trim();
        await db.SaveChangesAsync(ct);

        await notifications.NotifyAsync(
            [request.RequestedByUserId], NotificationType.RequestDecision,
            $"Your {Describe(request.Type)} request was rejected",
            await SummaryAsync(id, ct) + $" Reason: {request.DecisionComment}",
            Link(id), caller.UserId, ct);

        return await GetDtoAsync(id, ct);
    }

    /// <summary>The requester picks a new time or hall; the request starts a new approval round.</summary>
    public async Task<ClassRequestResultDto> ChangeTimeAsync(Caller caller, Guid id, ChangeRequestTime input, CancellationToken ct)
    {
        var request = await LoadAsync(id, ct);
        EnsureRequester(caller, request);
        if (request.Status is not (ClassRequestStatus.Pending or ClassRequestStatus.NeedsNewTime))
        {
            throw InvalidStatus(request, "changed");
        }

        request.HallId = input.HallId;
        request.Date = input.Date;
        request.StartTime = input.StartTime;
        request.EndTime = input.EndTime;
        request.Status = ClassRequestStatus.Pending;
        request.ApprovalsGiven = 0;
        request.Round++;
        request.DecisionComment = null;

        var check = await PreviewAsync(request, ct);
        await db.SaveChangesAsync(ct);

        await notifications.NotifyAsync(
            await ApproverIdsAsync(request.RequestedByUserId), NotificationType.RequestDecision,
            $"{Describe(request.Type)} request has a new time",
            await SummaryAsync(id, ct), Link(id), caller.UserId, ct);

        return new ClassRequestResultDto(await GetDtoAsync(id, ct), check);
    }

    public async Task<ClassRequestDto> CancelAsync(Caller caller, Guid id, CancellationToken ct)
    {
        var request = await LoadAsync(id, ct);
        EnsureRequester(caller, request);
        if (request.Status is not (ClassRequestStatus.Pending or ClassRequestStatus.NeedsNewTime))
        {
            throw InvalidStatus(request, "withdrawn");
        }

        request.Status = ClassRequestStatus.Cancelled;
        await db.SaveChangesAsync(ct);
        return await GetDtoAsync(id, ct);
    }

    // ---------- Read ----------

    public Task<PagedResult<ClassRequestDto>> ListAsync(Caller caller, ClassRequestQuery query, CancellationToken ct)
    {
        var q = db.ClassRequests.AsNoTracking();
        if (query.Mine || !caller.IsApprover)
        {
            q = q.Where(r => r.RequestedByUserId == caller.UserId);
        }

        if (query.Status is { } status)
        {
            q = q.Where(r => r.Status == status);
        }

        return q.OrderByDescending(r => r.Id).Select(ToDto(db)).ToPagedAsync(query, ct);
    }

    public async Task<ClassRequestDto> GetAsync(Caller caller, Guid id, CancellationToken ct)
    {
        var request = await db.ClassRequests.AsNoTracking()
            .Where(r => r.Id == id)
            .Select(r => new { r.RequestedByUserId, LecturerUserId = r.Lecturer.UserId })
            .SingleOrDefaultAsync(ct) ?? throw new NotFoundException("Class request", id);

        // Not yours and not an approver: report "not found", so ids cannot be probed.
        if (!caller.IsApprover && request.RequestedByUserId != caller.UserId && request.LecturerUserId != caller.UserId)
        {
            throw new NotFoundException("Class request", id);
        }

        return await GetDtoAsync(id, ct);
    }

    // ---------- Booking ----------

    /// <summary>
    /// Final approval: checks the slot again (another class may have taken it since the request
    /// was made) and books it, or sends it back as NEEDS_NEW_TIME. One transaction.
    /// </summary>
    private async Task<ClassRequestResultDto> BookAsync(Caller caller, ClassRequest request, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        SessionOutcome outcome;
        try
        {
            outcome = await sessions.CreateAsync(await ToSessionRequestAsync(request, ct), ct);
        }
        catch (ApiException ex) when (ex.Status is StatusCodes.Status400BadRequest or StatusCodes.Status409Conflict)
        {
            // For example the date has passed (NO_CLASS_DATES) or the semester closed.
            outcome = new SessionOutcome(null, new ClashCheckDto(true, 0, [new ClashItemDto(ex.Code, ex.Message, request.Date)], []));
        }

        if (outcome.Saved is { } saved)
        {
            var session = await db.Sessions.SingleAsync(s => s.Id == saved.Session.Id, ct);
            session.Source = request.Type switch
            {
                ClassRequestType.Extra => SessionSource.Extra,
                ClassRequestType.Makeup => SessionSource.Makeup,
                _ => SessionSource.Revision,
            };
            request.SessionId = session.Id;
            request.Status = ClassRequestStatus.Approved;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            var summary = await SummaryAsync(request.Id, ct);
            await notifications.NotifyAsync(
                [request.RequestedByUserId], NotificationType.RequestDecision,
                $"Your {Describe(request.Type)} request was approved", summary, Link(request.Id), caller.UserId, ct);
            await notifications.NotifyAsync(
                await AffectedByNewClassAsync(request, ct), NotificationType.TimetableChange,
                $"New {Describe(request.Type)} class", summary, "/timetable", caller.UserId, ct);

            return new ClassRequestResultDto(await GetDtoAsync(request.Id, ct),
                new ClashCheckDto(false, 1, [], saved.Warnings));
        }

        var check = outcome.Clashes!;
        request.Status = ClassRequestStatus.NeedsNewTime;
        request.DecisionComment = check.HardClashes.FirstOrDefault()?.Message ?? "The slot is no longer free.";
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        await notifications.NotifyAsync(
            [request.RequestedByUserId], NotificationType.RequestDecision,
            $"Your {Describe(request.Type)} request needs a new time",
            await SummaryAsync(request.Id, ct) + $" {request.DecisionComment} Please choose another time.",
            Link(request.Id), caller.UserId, ct);

        return new ClassRequestResultDto(await GetDtoAsync(request.Id, ct), check);
    }

    private async Task<ClashCheckDto> PreviewAsync(ClassRequest request, CancellationToken ct)
    {
        ClashCheckDto check;
        try
        {
            check = await sessions.ValidateAsync(await ToSessionRequestAsync(request, ct), ct);
        }
        catch (TimetableException ex) when (ex.Code == "INVALID_SESSION")
        {
            // The calendar refuses a one-off date on a holiday, exam or study week.
            throw new RequestException(StatusCodes.Status400BadRequest, "NOT_A_TEACHING_DAY", "Not a teaching day", ex.Message);
        }

        if (check.ClassCount == 0)
        {
            throw new RequestException(StatusCodes.Status400BadRequest, "NOT_A_TEACHING_DAY", "Not a teaching day",
                $"{request.Date:ddd d MMM yyyy} is not a future teaching day of this offering's semester.");
        }

        return check;
    }

    private async Task<SessionRequest> ToSessionRequestAsync(ClassRequest request, CancellationToken ct)
    {
        // A makeup keeps the kind of class it replaces (lecture, lab or tutorial).
        var type = SessionType.Lecture;
        if (request.ReplacesOccurrenceId is { } replaced)
        {
            type = await db.Occurrences.Where(o => o.Id == replaced).Select(o => o.Session.SessionType).SingleAsync(ct);
        }

        return new SessionRequest(
            request.OfferingId, request.LecturerId, request.HallId, request.Date.DayOfWeek,
            request.StartTime, request.EndTime, type, Recurrence.Once, request.Date,
            request.IsOnline, request.GroupNumber);
    }

    // ---------- Rules ----------

    /// <summary>
    /// Lecturers request for offerings they are allocated to and teach it themselves.
    /// Student representatives request revision classes for their own batch, taught by the
    /// offering's main lecturer.
    /// </summary>
    private async Task<Guid> ResolveLecturerAsync(Caller caller, ClassRequestType type, Guid offeringId, Guid batchId, CancellationToken ct)
    {
        if (caller.Roles.Contains(Roles.Lecturer))
        {
            var lecturerId = await db.Lecturers.Where(l => l.UserId == caller.UserId).Select(l => (Guid?)l.Id).FirstOrDefaultAsync(ct)
                ?? throw new RequestException(StatusCodes.Status403Forbidden, "NOT_A_LECTURER", "No lecturer record",
                    "Your account is not linked to a lecturer record. Ask an administrator.");
            await TimetableGuards.EnsureAllocatedAsync(db, offeringId, lecturerId, ct);
            return lecturerId;
        }

        if (caller.Roles.Contains(Roles.StudentRep))
        {
            if (type != ClassRequestType.Revision)
            {
                throw new RequestException(StatusCodes.Status400BadRequest, "REVISION_ONLY", "Revision classes only",
                    "Student representatives can request revision classes. Extra and makeup classes are requested by lecturers.");
            }

            var myBatch = await db.Users.Where(u => u.Id == caller.UserId).Select(u => u.BatchId).SingleOrDefaultAsync(ct);
            if (myBatch != batchId)
            {
                throw new RequestException(StatusCodes.Status403Forbidden, "NOT_YOUR_BATCH", "Not your batch",
                    "You can only request classes for your own batch.");
            }

            return await db.Allocations
                       .Where(a => a.OfferingId == offeringId)
                       .OrderBy(a => a.Role == AllocationRole.Main ? 0 : 1)
                       .Select(a => (Guid?)a.LecturerId)
                       .FirstOrDefaultAsync(ct)
                   ?? throw new RequestException(StatusCodes.Status400BadRequest, "NO_LECTURER", "No lecturer",
                       "No lecturer is allocated to this subject yet, so a class cannot be requested.");
        }

        throw new RequestException(StatusCodes.Status403Forbidden, "NOT_ALLOWED", "Not allowed",
            "Only lecturers and student representatives can request classes.");
    }

    private async Task EnsureReplacesCancelledClassAsync(Guid occurrenceId, Guid offeringId, CancellationToken ct)
    {
        var replaced = await db.Occurrences.AsNoTracking()
            .Where(o => o.Id == occurrenceId)
            .Select(o => new { o.Status, o.Session.OfferingId })
            .SingleOrDefaultAsync(ct) ?? throw new NotFoundException("Class", occurrenceId);

        if (replaced.OfferingId != offeringId || replaced.Status != OccurrenceStatus.Cancelled)
        {
            throw new RequestException(StatusCodes.Status400BadRequest, "NOT_A_CANCELLED_CLASS", "Not a cancelled class",
                "A makeup must replace a cancelled class of the same subject and batch.");
        }
    }

    private static void EnsureStatus(ClassRequest request, ClassRequestStatus expected, string action)
    {
        if (request.Status != expected)
        {
            throw InvalidStatus(request, action);
        }
    }

    private static RequestException InvalidStatus(ClassRequest request, string action) =>
        new(StatusCodes.Status409Conflict, "INVALID_STATUS", "Request cannot change",
            $"This request is {request.Status} and cannot be {action}.");

    /// <summary>Someone can be both a lecturer and a coordinator: another person must decide their requests.</summary>
    private static void EnsureNotOwnRequest(Caller caller, ClassRequest request)
    {
        if (request.RequestedByUserId == caller.UserId)
        {
            throw new RequestException(StatusCodes.Status409Conflict, "OWN_REQUEST", "This is your own request",
                "Another coordinator or an administrator must decide it.");
        }
    }

    private static void EnsureRequester(Caller caller, ClassRequest request)
    {
        if (request.RequestedByUserId != caller.UserId)
        {
            throw new NotFoundException("Class request", request.Id);
        }
    }

    // ---------- Helpers ----------

    private async Task<ClassRequest> LoadAsync(Guid id, CancellationToken ct) =>
        await db.ClassRequests.SingleOrDefaultAsync(r => r.Id == id, ct) ?? throw new NotFoundException("Class request", id);

    /// <summary>The coordinators who can decide, or the admins when the requester is the only one.</summary>
    private async Task<IReadOnlyList<string>> ApproverIdsAsync(string requesterId)
    {
        async Task<List<string>> InRoleAsync(string role) =>
            (await users.GetUsersInRoleAsync(role)).Where(u => u.IsActive && u.Id != requesterId).Select(u => u.Id).ToList();

        var coordinators = await InRoleAsync(Roles.Coordinator);
        return coordinators.Count > 0 ? coordinators : await InRoleAsync(Roles.Admin);
    }

    /// <summary>The lecturer and everyone in the batch (students and representatives).</summary>
    private async Task<IEnumerable<string>> AffectedByNewClassAsync(ClassRequest request, CancellationToken ct)
    {
        var batchId = await db.Offerings.Where(o => o.Id == request.OfferingId).Select(o => o.BatchId).SingleAsync(ct);
        var ids = await db.Users.Where(u => u.BatchId == batchId).Select(u => u.Id).ToListAsync(ct);
        var lecturerUser = await db.Lecturers.Where(l => l.Id == request.LecturerId).Select(l => l.UserId).SingleOrDefaultAsync(ct);
        if (lecturerUser is not null)
        {
            ids.Add(lecturerUser);
        }

        return ids;
    }

    private async Task<string> SummaryAsync(Guid id, CancellationToken ct)
    {
        var r = await GetDtoAsync(id, ct);
        return $"{r.SubjectCode} for {r.BatchName} on {r.Date:ddd d MMM}, {r.StartTime:HH\\:mm}–{r.EndTime:HH\\:mm}, {r.HallName}.";
    }

    private static string Describe(ClassRequestType type) => type switch
    {
        ClassRequestType.Extra => "extra class",
        ClassRequestType.Makeup => "makeup class",
        _ => "revision class",
    };

    private static string Link(Guid id) => $"/requests/{id}";

    private Task<ClassRequestDto> GetDtoAsync(Guid id, CancellationToken ct) =>
        db.ClassRequests.AsNoTracking().Where(r => r.Id == id).Select(ToDto(db)).SingleAsync(ct);

    private static System.Linq.Expressions.Expression<Func<ClassRequest, ClassRequestDto>> ToDto(ApplicationDbContext db) =>
        r => new ClassRequestDto(
            r.Id,
            r.Type,
            r.Status,
            db.Users.Where(u => u.Id == r.RequestedByUserId).Select(u => u.FullName).FirstOrDefault() ?? "",
            r.RequestedByUserId,
            r.OfferingId,
            r.Offering.Subject.Code,
            r.Offering.Subject.Name,
            r.Offering.BatchId,
            r.Offering.Batch.Name,
            r.LecturerId,
            (r.Lecturer.Title + " " + r.Lecturer.FullName).Trim(),
            r.HallId,
            r.Hall.Name,
            r.Date,
            r.StartTime,
            r.EndTime,
            r.IsOnline,
            r.GroupNumber,
            r.Purpose,
            r.Participants,
            r.ReplacesOccurrenceId,
            r.RequiredApprovals,
            r.ApprovalsGiven,
            r.DecisionComment,
            r.SessionId,
            r.CreatedAt,
            r.Approvals
                .OrderBy(a => a.Round).ThenBy(a => a.Step)
                .Select(a => new ApprovalDto(
                    a.Round, a.Step, a.Decision,
                    db.Users.Where(u => u.Id == a.ApproverUserId).Select(u => u.FullName).FirstOrDefault() ?? "",
                    a.Comment, a.CreatedAt))
                .ToList());
}
