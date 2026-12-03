using Timetable.Api.Common.Paging;
using Timetable.Api.Contracts.Academic;
using Timetable.Api.Domain.Halls;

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
    string? RecordedBy, string? RecordedByName, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) : IHasId;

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
