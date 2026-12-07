using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Common;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Domain.Timetable;

namespace Timetable.Api.Domain.Requests;

public enum ClassRequestType
{
    /// <summary>An additional class (lecturers).</summary>
    Extra,

    /// <summary>Replaces a cancelled class (lecturers).</summary>
    Makeup,

    /// <summary>A revision session (student representatives or lecturers).</summary>
    Revision,
}

/// <summary>
/// PENDING -> (each approval step) -> APPROVED, or REJECTED, or NEEDS_NEW_TIME when the slot
/// was taken before the final approval. A NEEDS_NEW_TIME request goes back to PENDING when the
/// requester picks a new time. The requester can CANCEL while it is PENDING or NEEDS_NEW_TIME.
/// </summary>
public enum ClassRequestStatus
{
    Pending,
    Approved,
    Rejected,
    NeedsNewTime,
    Cancelled,
}

/// <summary>A request for an extra, makeup or revision class (Member 5; FR-25, AD-02, SD-02).</summary>
public class ClassRequest : BaseEntity
{
    public ClassRequestType Type { get; set; }

    public ClassRequestStatus Status { get; set; } = ClassRequestStatus.Pending;

    /// <summary>The Identity user who asked (a lecturer or a student representative).</summary>
    public string RequestedByUserId { get; set; } = string.Empty;

    public Guid OfferingId { get; set; }

    /// <summary>Who will teach it: the requesting lecturer, or the offering's main lecturer.</summary>
    public Guid LecturerId { get; set; }

    public Guid HallId { get; set; }

    /// <summary>The class date in Sri Lanka.</summary>
    public DateOnly Date { get; set; }

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }

    public bool IsOnline { get; set; }

    /// <summary>The lab or tutorial group (1 = G1). Null means the whole batch.</summary>
    public int? GroupNumber { get; set; }

    public string Purpose { get; set; } = string.Empty;

    /// <summary>Expected number of students, if different from the batch size.</summary>
    public int? Participants { get; set; }

    /// <summary>For a makeup: the cancelled class it replaces.</summary>
    public Guid? ReplacesOccurrenceId { get; set; }

    /// <summary>How many approvals it needs; copied from configuration when it is submitted.</summary>
    public int RequiredApprovals { get; set; } = 1;

    /// <summary>Approvals given so far in the current round (reset when the time changes).</summary>
    public int ApprovalsGiven { get; set; }

    /// <summary>Starts at 1 and goes up each time the requester picks a new time.</summary>
    public int Round { get; set; } = 1;

    /// <summary>The last decision's comment or reason, shown to the requester.</summary>
    public string? DecisionComment { get; set; }

    /// <summary>The one-off session created on approval.</summary>
    public Guid? SessionId { get; set; }

    public Offering Offering { get; set; } = null!;
    public Lecturer Lecturer { get; set; } = null!;
    public Hall Hall { get; set; } = null!;
    public Session? Session { get; set; }
    public ICollection<ApprovalRecord> Approvals { get; set; } = [];
}

public enum ApprovalDecision
{
    Approved,
    Rejected,
}

/// <summary>One approver's decision on one round of a request.</summary>
public class ApprovalRecord : BaseEntity
{
    public Guid ClassRequestId { get; set; }

    /// <summary>Which approval this was in its round: 1 for the first approver, 2 for the next.</summary>
    public int Step { get; set; }

    /// <summary>Increases each time the requester picks a new time, so earlier decisions stay as history.</summary>
    public int Round { get; set; } = 1;

    public string ApproverUserId { get; set; } = string.Empty;

    public ApprovalDecision Decision { get; set; }

    public string? Comment { get; set; }

    public ClassRequest ClassRequest { get; set; } = null!;
}
