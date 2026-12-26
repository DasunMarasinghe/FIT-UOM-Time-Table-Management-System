using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Timetable;
using Timetable.Api.Domain.Requests;

namespace Timetable.Api.Contracts.Requests;

/// <summary>POST /api/v1/class-requests</summary>
public record SubmitClassRequest(
    ClassRequestType Type,
    Guid OfferingId,
    Guid HallId,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string Purpose,
    int? Participants = null,
    Guid? ReplacesOccurrenceId = null,
    bool IsOnline = false,
    int? GroupNumber = null);

/// <summary>PUT /api/v1/class-requests/{id}/time — pick a new time (or hall).</summary>
public record ChangeRequestTime(Guid HallId, DateOnly Date, TimeOnly StartTime, TimeOnly EndTime);

/// <summary>POST /api/v1/class-requests/{id}/approve</summary>
public record ApproveRequest(string? Comment = null);

/// <summary>POST /api/v1/class-requests/{id}/reject</summary>
public record RejectRequest(string Reason);

public class ClassRequestQuery : PageQuery
{
    public ClassRequestStatus? Status { get; set; }

    /// <summary>Only the caller's own requests. For approvers, who otherwise see everyone's.</summary>
    public bool Mine { get; set; }
}

public record ApprovalDto(
    int Round, int Step, ApprovalDecision Decision, string ApproverName, string? Comment, DateTimeOffset DecidedAt);

public record ClassRequestDto(
    Guid Id,
    ClassRequestType Type,
    ClassRequestStatus Status,
    string RequestedBy,
    string RequestedById,
    Guid OfferingId,
    string SubjectCode,
    string SubjectName,
    Guid BatchId,
    string BatchName,
    Guid LecturerId,
    string LecturerName,
    Guid HallId,
    string HallName,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    bool IsOnline,
    int? GroupNumber,
    string Purpose,
    int? Participants,
    Guid? ReplacesOccurrenceId,
    int RequiredApprovals,
    int ApprovalsGiven,
    string? DecisionComment,
    Guid? SessionId,
    DateTimeOffset CreatedAt,
    IReadOnlyList<ApprovalDto> Approvals);

/// <summary>A request plus the clash check made for it (warnings, or why it needs a new time).</summary>
public record ClassRequestResultDto(ClassRequestDto Request, ClashCheckDto? Check);
