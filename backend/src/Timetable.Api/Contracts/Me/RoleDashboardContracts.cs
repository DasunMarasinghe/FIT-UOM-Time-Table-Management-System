using Timetable.Api.Domain.Halls;

namespace Timetable.Api.Contracts.Me;

// ---------- GET /api/v1/dashboard/admin (screen 11) ----------

public record ActiveSemesterDto(Guid Id, string Name);

/// <param name="Roles">How many roles are set up.</param>
/// <param name="ActiveSemester">Null when no semester is ACTIVE.</param>
public record AdminDashboardDto(
    int UserAccounts,
    int Subjects,
    int Batches,
    int Halls,
    int Roles,
    int DegreeProgrammes,
    int Lecturers,
    ActiveSemesterDto? ActiveSemester,
    int AvailableHalls,
    int HallsUnderMaintenance);

// ---------- GET /api/v1/dashboard/hall (screen 22) ----------

public enum HallStatus
{
    Available,

    /// <summary>Closed for maintenance right now.</summary>
    Maintenance,
}

/// <param name="Equipment">Only equipment in working order.</param>
/// <param name="MaintenanceUntil">When the current closure ends; null if the hall is available.</param>
public record HallStatusDto(
    Guid HallId, string Name, Guid BuildingId, string BuildingName, int Capacity, HallType HallType,
    IReadOnlyList<string> Equipment, HallStatus Status, DateTimeOffset? MaintenanceUntil);

/// <summary>Upcoming classes in a hall that is, or will be, closed. Plan their move at /maintenance/{id}/relocation-plan.</summary>
public record DisplacedSessionsDto(
    Guid MaintenanceId, Guid HallId, string HallName, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    string Reason, int ClassesAffected);

/// <summary>The part of a CA exam held in one of the manager's halls: who sits there, by index number.</summary>
public record HallExamRoomDto(Guid HallId, string HallName, string FirstIndex, string LastIndex, int StudentCount);

/// <summary>A scheduled CA exam that uses at least one of the manager's halls (only those rooms are listed).</summary>
public record HallExamDto(
    Guid ExamId, string SubjectCode, string SubjectName, string BatchName,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, IReadOnlyList<HallExamRoomDto> Rooms);

/// <param name="TodaysBookings">Classes today in these halls that are not cancelled, CA exams included.</param>
/// <param name="UpcomingExams">Scheduled CA exams that have not ended, soonest first (at most 10).</param>
public record HallDashboardDto(
    int ManagedHalls,
    int AvailableHalls,
    int UnderMaintenance,
    int TodaysBookings,
    IReadOnlyList<HallStatusDto> Halls,
    IReadOnlyList<DisplacedSessionsDto> DisplacedSessions,
    IReadOnlyList<HallExamDto> UpcomingExams);
