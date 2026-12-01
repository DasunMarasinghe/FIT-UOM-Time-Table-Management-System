using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Academic;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Contracts.Timetable;

// Member 3: sessions (weekly patterns) and occurrences (dated classes).
// Enums are sent as UPPER_SNAKE text, e.g. "MONDAY", "LECTURE", "ODD_WEEKS".
// Times of day are Sri Lanka time ("08:15:00"); StartsAt/EndsAt are UTC instants.

/// <summary>Used for POST /sessions, PUT /sessions/{id} and POST /sessions/validate.</summary>
/// <param name="HallId">TEMPORARY: any id until Member 4's halls exist.</param>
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
