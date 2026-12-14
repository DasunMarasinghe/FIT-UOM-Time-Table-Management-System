using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Timetable;
using Timetable.Api.Domain.Changes;

namespace Timetable.Api.Contracts.Changes;

/// <summary>POST /api/v1/occurrences/{id}/cancel</summary>
public record CancelClassRequest(string Reason);

/// <summary>POST /api/v1/occurrences/{id}/reschedule. Leave HallId out to keep the hall.</summary>
public record RescheduleClassRequest(
    DateOnly Date, TimeOnly StartTime, TimeOnly EndTime, string Reason, Guid? HallId = null);

/// <summary>POST /api/v1/occurrences/{id}/relocate</summary>
public record RelocateClassRequest(Guid HallId, string Reason);

public class SessionChangeQuery : PageQuery
{
    public Guid? OccurrenceId { get; set; }
    public Guid? BatchId { get; set; }

    /// <summary>Filters on the class's date before the change.</summary>
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
}

public record SessionChangeDto(
    Guid Id,
    Guid OccurrenceId,
    SessionChangeType Type,
    string SubjectCode,
    string SubjectName,
    Guid BatchId,
    string BatchName,
    string LecturerName,
    DateOnly PreviousDate,
    TimeOnly PreviousStartTime,
    TimeOnly PreviousEndTime,
    string PreviousHallName,
    DateOnly? NewDate,
    TimeOnly? NewStartTime,
    TimeOnly? NewEndTime,
    string? NewHallName,
    string Reason,
    string ChangedBy,
    DateTimeOffset ChangedAt);

/// <summary>The saved change and any warnings the clash check raised (for example a small hall).</summary>
public record ClassChangeResultDto(SessionChangeDto Change, IReadOnlyList<ClashItemDto> Warnings);

// ---------- Applying a maintenance relocation plan ----------

/// <summary>POST /api/v1/maintenance/{id}/relocate-classes. Leave OccurrenceIds out to move every class that has a new hall.</summary>
public record ApplyRelocationRequest(IReadOnlyList<Guid>? OccurrenceIds = null);

public enum RelocationResult
{
    Moved,

    /// <summary>The plan found no free hall, so the class stays; reschedule it by hand.</summary>
    NotPlaced,

    /// <summary>Something changed since the plan was made, for example the new hall was booked.</summary>
    Failed,
}

public record RelocatedClassDto(
    Guid OccurrenceId, DateOnly Date, TimeOnly StartTime, string SubjectCode, string BatchName,
    RelocationResult Result, string? NewHallName, string? Message);

public record ApplyRelocationResultDto(
    Guid MaintenanceId, int Moved, int NotPlaced, int Failed, IReadOnlyList<RelocatedClassDto> Classes);
