namespace Timetable.Api.Contracts.Student;

/// <summary>Batch fields are null until the student is placed in a batch.</summary>
public sealed record StudentProfileDto(
    string FullName,
    string Email,
    Guid? BatchId,
    string? BatchName,
    string? ProgrammeName,
    int? IntakeYear);

public sealed class StudentTimetableQuery
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
}
