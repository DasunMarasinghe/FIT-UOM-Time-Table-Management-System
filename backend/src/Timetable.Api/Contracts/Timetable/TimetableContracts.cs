using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Domain.Academic;
using Timetable.Application.Timetable.Problems;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Contracts.Timetable;

// Member 3: sessions (weekly patterns) and occurrences (dated classes).
// Enums are sent as UPPER_SNAKE text, e.g. "MONDAY", "LECTURE", "ODD_WEEKS".
// Times of day are Sri Lanka time ("08:15:00"); StartsAt/EndsAt are UTC instants.

/// <summary>
/// Used for POST /sessions, PUT /sessions/{id} and POST /sessions/validate.
/// The lecturer must be allocated (MAIN or ASSISTANT) to the offering.
/// </summary>
/// <param name="HallId">A hall from /api/v1/halls (Member 4).</param>
/// <param name="GroupNumber">Lab or tutorial group (1 = G1); null for the whole batch.</param>
public record SessionRequest(
    Guid OfferingId,
    Guid LecturerId,
    Guid HallId,
    DayOfWeek DayOfWeek,
    TimeOnly StartTime,
    TimeOnly EndTime,
    SessionType SessionType,
    Recurrence Recurrence = Recurrence.Weekly,
    DateOnly? OnceDate = null,
    bool IsOnline = false,
    int? GroupNumber = null);

public record SessionDto(
    Guid Id,
    Guid OfferingId,
    Guid SemesterId,
    string SubjectCode,
    string SubjectName,
    Guid BatchId,
    string BatchName,
    Guid LecturerId,
    string LecturerName,
    Guid HallId,
    string HallName,
    DayOfWeek DayOfWeek,
    TimeOnly StartTime,
    TimeOnly EndTime,
    SessionType SessionType,
    Recurrence Recurrence,
    DateOnly? OnceDate,
    SessionSource Source,
    bool IsOnline,
    int? GroupNumber,
    int ClassCount,
    int RoomCount,
    Guid? ExamId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt) : IHasId;

public class SessionQuery : PageQuery
{
    public Guid? SemesterId { get; set; }
    public Guid? OfferingId { get; set; }
    public Guid? BatchId { get; set; }
    public Guid? LecturerId { get; set; }
    public Guid? HallId { get; set; }
}

/// <summary>One clash or warning. Date is the class date in Sri Lanka.</summary>
public record ClashItemDto(string Code, string Message, DateOnly Date);

/// <summary>Response of POST /sessions/validate.</summary>
public record ClashCheckDto(
    bool HasHardClashes,
    int ClassCount,
    IReadOnlyList<ClashItemDto> HardClashes,
    IReadOnlyList<ClashItemDto> Warnings);

/// <summary>Response of POST and PUT /sessions: the saved session and any warnings.</summary>
public record SessionSavedDto(SessionDto Session, IReadOnlyList<ClashItemDto> Warnings) : IHasId
{
    public Guid Id => Session.Id;
}

public record OccurrenceDto(
    Guid Id,
    Guid SessionId,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string SubjectCode,
    SessionType SessionType,
    Guid BatchId,
    string BatchName,
    int? GroupNumber,
    Guid LecturerId,
    string LecturerName,
    Guid HallId,
    string HallName,
    bool IsOnline,
    OccurrenceStatus Status);

/// <summary>GET /occurrences: dates are Sri Lanka dates, both inclusive, at most 62 days apart.</summary>
public class OccurrenceQuery
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public Guid? SemesterId { get; set; }
    public Guid? BatchId { get; set; }
    public Guid? LecturerId { get; set; }
    public Guid? HallId { get; set; }
}

// ---------- Free slots and unallocated offerings ----------

/// <summary>GET /free-slots. Batch and semester come from the offering.</summary>
/// <param name="Minutes">Class length: a multiple of 15, and 60 or 120 for lectures.</param>
/// <param name="From">First date to search, only for ONCE.</param>
public class FreeSlotQuery
{
    public Guid OfferingId { get; set; }
    public Guid LecturerId { get; set; }
    public int Minutes { get; set; } = 120;
    public SessionType SessionType { get; set; } = SessionType.Lecture;
    public Recurrence Recurrence { get; set; } = Recurrence.Weekly;
    public int? GroupNumber { get; set; }

    /// <summary>
    /// When set, only times when this hall is free. Otherwise each slot gets the best-fit hall.
    /// </summary>
    public Guid? HallId { get; set; }
    public bool IsOnline { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public int Limit { get; set; } = 10;

    /// <summary>Time window, e.g. earliestStart=10:00&amp;latestEnd=15:00. Either may be left out.</summary>
    public TimeOnly? EarliestStart { get; set; }
    public TimeOnly? LatestEnd { get; set; }

    /// <summary>Equipment ids the hall must have, e.g. ?equipment={projector}&amp;equipment={...}.</summary>
    public List<Guid> Equipment { get; set; } = [];
}

/// <param name="FirstDate">The first date the slot applies to.</param>
/// <param name="DateCount">How many dates it applies to (1 for a ONCE search).</param>
/// <param name="Score">0 to 100, higher is better.</param>
/// <param name="HallId">The best-fit hall free on every date, or the hall that was asked for.</param>
/// <param name="SpareSeats">Seats left over; negative when the hall asked for is too small.</param>
/// <param name="HallCapacity">Seats in the hall.</param>
/// <param name="HallEquipment">Names of the hall's working equipment, A to Z.</param>
public record FreeSlotDto(
    DayOfWeek DayOfWeek,
    TimeOnly StartTime,
    TimeOnly EndTime,
    DateOnly FirstDate,
    int DateCount,
    int Score,
    IReadOnlyList<string> Reasons,
    Guid HallId,
    string HallName,
    int SpareSeats,
    int HallCapacity,
    IReadOnlyList<string> HallEquipment);

// ---------- Coordinator dashboard ----------

/// <summary>Numbers for one semester. "This week" is Monday to Sunday in Sri Lanka.</summary>
public record CoordinatorDashboardDto(
    Guid SemesterId,
    string AcademicYear,
    int Number,
    SemesterStatus Status,
    int Sessions,
    DateOnly WeekStart,
    int ClassesThisWeek,
    int ClassesToday,
    int CancelledThisWeek,
    int MovedThisWeek,
    int OfferingsNotScheduled,
    int OfferingsPartlyScheduled,
    int BlockingProblems,
    int WarningProblems);

public enum ScheduleStatus { NotScheduled, PartlyScheduled }

public class UnallocatedQuery : PageQuery
{
    public Guid? SemesterId { get; set; }
    public Guid? BatchId { get; set; }
}

/// <param name="RequiredHours">The subject's weekly hours.</param>
/// <param name="PlannedHours">Weekly hours one student has in the timetable so far.</param>
public record UnallocatedOfferingDto(
    Guid OfferingId,
    Guid SemesterId,
    string SubjectCode,
    string SubjectName,
    Guid BatchId,
    string BatchName,
    decimal RequiredHours,
    decimal PlannedHours,
    decimal MissingHours,
    ScheduleStatus Status);

// ---------- Timetable problems and fixes ----------

/// <summary>GET /clashes. Severity: BLOCKING or WARNING; omit for both.</summary>
public class ProblemQuery
{
    public Guid SemesterId { get; set; }
    public Guid? BatchId { get; set; }
    public ProblemSeverity? Severity { get; set; }
}

/// <summary>One kind of problem in one session.</summary>
/// <param name="Id">"{sessionId}-{CODE}"; use it to ask for fixes.</param>
/// <param name="Dates">The class dates that have the problem (empty for NO_CLASSES).</param>
/// <param name="AffectsEveryDate">True when every future class of the session has it, so moving the session fixes it.</param>
public record TimetableProblemDto(
    string Id,
    string Code,
    ProblemSeverity Severity,
    string Message,
    Guid SessionId,
    string SubjectCode,
    string BatchName,
    int? GroupNumber,
    string LecturerName,
    string HallName,
    DayOfWeek DayOfWeek,
    TimeOnly StartTime,
    TimeOnly EndTime,
    IReadOnlyList<DateOnly> Dates,
    bool AffectsEveryDate);

/// <param name="SessionUpdate">
/// For a whole-session fix: the body to send to PUT /sessions/{sessionId} to apply it. Null for a
/// one-class move, which is applied with POST /occurrences/{occurrenceId}/reschedule.
/// </param>
public record ClashFixDto(
    int Rank,
    FixKind Kind,
    string Description,
    Guid HallId,
    string HallName,
    DayOfWeek DayOfWeek,
    TimeOnly StartTime,
    TimeOnly EndTime,
    DateOnly? Date,
    Guid? OccurrenceId,
    bool ApplyNow,
    IReadOnlyList<string> Reasons,
    SessionRequest? SessionUpdate);

/// <param name="Note">Why there are no fixes, or what applying them needs.</param>
public record ClashFixesDto(TimetableProblemDto Problem, IReadOnlyList<ClashFixDto> Fixes, string? Note);
