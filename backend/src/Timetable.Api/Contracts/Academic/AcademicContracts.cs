using Timetable.Api.Common.Paging;
using Timetable.Api.Domain.Academic;

namespace Timetable.Api.Contracts.Academic;

/// <summary>Every response DTO has an Id (used for the Location header on create).</summary>
public interface IHasId
{
    Guid Id { get; }
}

// Request bodies are used for both POST (create) and PUT (full update).
// Responses are flat DTOs with the related names included for display.

// ---------- Departments ----------
public record DepartmentRequest(string Code, string Name);

public record DepartmentDto(Guid Id, string Code, string Name, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) : IHasId;

// ---------- Degree programmes ----------
public record DegreeProgrammeRequest(string Code, string Name, Guid DepartmentId, ProgrammeStatus Status = ProgrammeStatus.Active);

public record DegreeProgrammeDto(
    Guid Id, string Code, string Name, Guid DepartmentId, string DepartmentCode, ProgrammeStatus Status,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) : IHasId;

public class DegreeProgrammeQuery : PageQuery
{
    public Guid? DepartmentId { get; set; }
    public ProgrammeStatus? Status { get; set; }
}

// ---------- Batches ----------
public record BatchRequest(string Name, Guid DegreeProgrammeId, int IntakeYear, int Size);

public record BatchDto(
    Guid Id, string Name, Guid DegreeProgrammeId, string DegreeProgrammeCode, int IntakeYear, int Size,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) : IHasId;

public class BatchQuery : PageQuery
{
    public Guid? DegreeProgrammeId { get; set; }
    public int? IntakeYear { get; set; }
}

// ---------- Subjects ----------
public record SubjectRequest(string Code, string Name, Guid DepartmentId, decimal Credits, int WeeklyHours);

public record SubjectDto(
    Guid Id, string Code, string Name, Guid DepartmentId, string DepartmentCode, decimal Credits, int WeeklyHours,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) : IHasId;

public class SubjectQuery : PageQuery
{
    public Guid? DepartmentId { get; set; }
}

// ---------- Semesters ----------
public record SemesterRequest(
    string AcademicYear, int Number, DateOnly StartDate, DateOnly EndDate,
    WeekPattern WeekPattern = WeekPattern.Weekly, SemesterStatus Status = SemesterStatus.Draft);

public record SemesterDto(
    Guid Id, string AcademicYear, int Number, DateOnly StartDate, DateOnly EndDate, WeekPattern WeekPattern,
    SemesterStatus Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) : IHasId;

public class SemesterQuery : PageQuery
{
    public SemesterStatus? Status { get; set; }
    public string? AcademicYear { get; set; }
}

// ---------- Academic calendar events ----------
public record CalendarEventRequest(Guid SemesterId, DateOnly StartsOn, DateOnly EndsOn, CalendarEventType Type, string Name);

public record CalendarEventDto(
    Guid Id, Guid SemesterId, DateOnly StartsOn, DateOnly EndsOn, CalendarEventType Type, string Name,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) : IHasId;

public class CalendarEventQuery : PageQuery
{
    public Guid? SemesterId { get; set; }
    public CalendarEventType? Type { get; set; }
}

// ---------- Lecturers ----------
public record LecturerRequest(
    string FullName, string? Email, string? UserId, Guid DepartmentId, string Title, int MaxWeeklyHours);

public record LecturerDto(
    Guid Id, string FullName, string? Email, string? UserId, Guid DepartmentId, string DepartmentCode,
    string Title, int MaxWeeklyHours, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) : IHasId;

public class LecturerQuery : PageQuery
{
    public Guid? DepartmentId { get; set; }
}

// ---------- Offerings ----------
public record OfferingRequest(Guid SemesterId, Guid SubjectId, Guid BatchId, int ExpectedStudents);

public record OfferingDto(
    Guid Id, Guid SemesterId, Guid SubjectId, string SubjectCode, string SubjectName,
    Guid BatchId, string BatchName, int ExpectedStudents, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) : IHasId;

public class OfferingQuery : PageQuery
{
    public Guid? SemesterId { get; set; }
    public Guid? BatchId { get; set; }
    public Guid? SubjectId { get; set; }
}
