using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Domain.Halls;
using Timetable.Application.Halls.Workload;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Contracts.Halls;

// Member 4: halls and lecturer allocation.
// Request bodies are used for both POST (create) and PUT (full update).
// Times are Sri Lanka local times ("08:00:00"); maintenance uses full date-times with an offset.

// ---------- Buildings ----------
/// <param name="ManagerId">The hall manager's user id, or null.</param>
public record BuildingRequest(string Name, string? Location, string? ManagerId);

public record BuildingDto(
    Guid Id, string Name, string? Location, string? ManagerId, string? ManagerName, int HallCount,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) : IHasId;

// ---------- Halls ----------
public record HallRequest(string Name, Guid BuildingId, int Capacity, HallType HallType);

public record HallDto(
    Guid Id, string Name, Guid BuildingId, string BuildingName, int Capacity, HallType HallType,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) : IHasId;

public class HallQuery : PageQuery
{
    public Guid? BuildingId { get; set; }
    public HallType? HallType { get; set; }

    /// <summary>Only halls with at least this many seats.</summary>
    public int? MinCapacity { get; set; }
}

// ---------- Equipment types ----------
public record EquipmentRequest(string Name);

public record EquipmentDto(Guid Id, string Name, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) : IHasId;

// ---------- Equipment in a hall: /halls/{hallId}/equipment ----------
public record HallEquipmentRequest(Guid EquipmentId, int Quantity, EquipmentCondition Condition = EquipmentCondition.Working);

public record HallEquipmentDto(
    Guid Id, Guid HallId, Guid EquipmentId, string EquipmentName, int Quantity, EquipmentCondition Condition,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) : IHasId;

// ---------- Opening hours of a hall: /halls/{hallId}/availability ----------
/// <param name="Available">True for an open window; false to mark the hall closed then.</param>
public record HallAvailabilityRequest(
    DayOfWeek DayOfWeek, TimeOnly StartTime, TimeOnly EndTime, bool Available = true,
    DateOnly? EffectiveFrom = null, DateOnly? EffectiveTo = null);

public record HallAvailabilityDto(
    Guid Id, Guid HallId, DayOfWeek DayOfWeek, TimeOnly StartTime, TimeOnly EndTime, bool Available,
    DateOnly? EffectiveFrom, DateOnly? EffectiveTo, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) : IHasId;

// ---------- Maintenance ----------
public record MaintenanceRequest(Guid HallId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string Reason);

public record MaintenanceDto(
    Guid Id, Guid HallId, string HallName, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string Reason,
    string? RecordedBy, string? RecordedByName, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) : IHasId
{
    /// <summary>
    /// Upcoming classes in the hall during this period. Filled when one record is returned,
    /// not in lists.
    /// </summary>
    public IReadOnlyList<AffectedClassDto>? AffectedClasses { get; init; }
}

public class MaintenanceQuery : PageQuery
{
    public Guid? HallId { get; set; }

    /// <summary>Only maintenance that ends after this time.</summary>
    public DateTimeOffset? From { get; set; }

    /// <summary>Only maintenance that starts before this time.</summary>
    public DateTimeOffset? To { get; set; }
}

// ---------- Lecturer availability: /me/availability and /lecturers/{id}/availability ----------
/// <param name="Available">True when the lecturer can teach then; false when they cannot.</param>
public record LecturerAvailabilityItem(
    DayOfWeek DayOfWeek, TimeOnly StartTime, TimeOnly EndTime, bool Available, string? Reason = null);

/// <summary>The lecturer's whole weekly list; saving it replaces every earlier window.</summary>
public record LecturerAvailabilityRequest(IReadOnlyList<LecturerAvailabilityItem> Windows);

public record LecturerAvailabilityDto(
    Guid LecturerId, string LecturerName, IReadOnlyList<LecturerAvailabilityWindowDto> Windows);

public record LecturerAvailabilityWindowDto(
    Guid Id, DayOfWeek DayOfWeek, TimeOnly StartTime, TimeOnly EndTime, bool Available, string? Reason);

// ---------- Allocations ----------
public record AllocationRequest(Guid OfferingId, Guid LecturerId, int WeeklyHours, AllocationRole Role = AllocationRole.Main);

public record AllocationDto(
    Guid Id, Guid OfferingId, Guid SemesterId, string SubjectCode, string SubjectName, string BatchName,
    Guid LecturerId, string LecturerName, int WeeklyHours, AllocationRole Role,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) : IHasId;

public class AllocationQuery : PageQuery
{
    public Guid? OfferingId { get; set; }
    public Guid? LecturerId { get; set; }
    public Guid? SemesterId { get; set; }
}

// ---------- Lecturer suggestions: /offerings/{offeringId}/lecturer-suggestions ----------
/// <param name="Score">0 to 100: department (30) + experience (25) + availability (25) + capacity (20).</param>
/// <param name="CurrentWeeklyHours">Hours already allocated to them in the offering's semester.</param>
/// <param name="OverLimit">True when taking the subject would pass their weekly maximum.</param>
public record LecturerSuggestionDto(
    Guid LecturerId, string LecturerName, string DepartmentCode, int Score,
    int DepartmentPoints, int ExperiencePoints, int AvailabilityPoints, int CapacityPoints,
    int PastSemesters, int CurrentWeeklyHours, int MaxWeeklyHours, int FreeWeeklyHours,
    bool OverLimit, string Reason, string? Warning);

// ---------- Workload: /workload and /workload/balance ----------
public class WorkloadQuery : PageQuery
{
    /// <summary>Defaults to the ACTIVE semester.</summary>
    public Guid? SemesterId { get; set; }
    public Guid? DepartmentId { get; set; }
    public WorkloadStatus? Status { get; set; }
}

public class BalanceQuery
{
    /// <summary>Defaults to the ACTIVE semester.</summary>
    public Guid? SemesterId { get; set; }
    public Guid? DepartmentId { get; set; }
}

/// <param name="WeekStart">A Monday.</param>
public record WorkloadWeekDto(DateOnly WeekStart, decimal Hours);

/// <param name="PlannedWeeklyHours">From allocations.</param>
/// <param name="AverageWeekHours">From dated classes, cancelled ones left out.</param>
/// <param name="LoadPercent">The planned or average week, whichever is more, against the maximum.</param>
/// <param name="Status">OVER above the maximum, NEAR from 90% of it, judged on the planned or busiest week.</param>
public record LecturerWorkloadDto(
    Guid LecturerId, string LecturerName, string DepartmentCode, int MaxWeeklyHours,
    int PlannedWeeklyHours, decimal AverageWeekHours, decimal BusiestWeekHours, DateOnly? BusiestWeek,
    int LoadPercent, WorkloadStatus Status, bool CanTakeMore, IReadOnlyList<WorkloadWeekDto> Weeks);

/// <param name="GapPercent">Percentage points between the most and least loaded lecturer: lower is fairer.</param>
public record DepartmentBalanceDto(
    Guid DepartmentId, string DepartmentCode, string DepartmentName, int GapPercent, int CanTakeMoreCount,
    IReadOnlyList<LecturerWorkloadDto> Lecturers);

// ---------- Best-fit hall matching: /halls/suggestions ----------
public class HallSuggestionQuery
{
    /// <summary>The batch taking the class. Its size is used unless Students is given.</summary>
    public Guid? BatchId { get; set; }

    /// <summary>Seats needed, for example the size of a lab group.</summary>
    public int? Students { get; set; }

    /// <summary>The class date, and its start and end times, in Sri Lanka.</summary>
    public DateOnly? Date { get; set; }
    public TimeOnly? Start { get; set; }
    public TimeOnly? End { get; set; }

    public SessionType SessionType { get; set; } = SessionType.Lecture;

    /// <summary>Equipment ids the hall must have in working order: ?equipment=id&amp;equipment=id.</summary>
    public List<Guid> Equipment { get; set; } = [];

    /// <summary>A class being moved, so it does not block a hall for itself.</summary>
    public Guid? ExcludeOccurrenceId { get; set; }
}

public record HallSuggestionDto(
    Guid HallId, string HallName, Guid BuildingId, string BuildingName, HallType HallType,
    int Capacity, int SpareSeats, bool SameBuildingAsPreviousClass, int BookingsThatDay);

// ---------- Maintenance impact: /maintenance/{id}/relocation-plan ----------
/// <param name="Date">With the times, in Sri Lanka.</param>
/// <param name="SeatsNeeded">The expected students; for a lab or tutorial group, at most the old hall's seats.</param>
public record AffectedClassDto(
    Guid OccurrenceId, DateOnly Date, TimeOnly StartTime, TimeOnly EndTime, string SubjectCode,
    Guid BatchId, string BatchName, int? GroupNumber, Guid LecturerId, string LecturerName,
    SessionType SessionType, bool IsOnline, int SeatsNeeded);

public record AlternativeTimeDto(
    DateOnly Date, TimeOnly StartTime, TimeOnly EndTime, HallSuggestionDto Hall, IReadOnlyList<string> Reasons);

/// <param name="NewHall">A free hall at the same time; null when there is none.</param>
/// <param name="Alternatives">Other times, only when there is no new hall.</param>
/// <param name="Note">Says why there is no new hall.</param>
public record RelocationDto(
    AffectedClassDto Class, HallSuggestionDto? NewHall, IReadOnlyList<AlternativeTimeDto> Alternatives, string? Note);

/// <summary>A proposal only: nothing in the timetable has changed.</summary>
public record RelocationPlanDto(
    Guid MaintenanceId, Guid HallId, string HallName, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string Reason,
    int AffectedCount, int PlacedCount, int UnplacedCount, IReadOnlyList<RelocationDto> Moves);
