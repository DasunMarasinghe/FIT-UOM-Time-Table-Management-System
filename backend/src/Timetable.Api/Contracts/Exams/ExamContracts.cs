using Timetable.Api.Common.Paging;
using Timetable.Api.Domain.Exams;
using Timetable.Api.Domain.Halls;

namespace Timetable.Api.Contracts.Exams;

/// <summary>
/// POST /api/v1/exams/options: find the best times for a CA exam.
/// <paramref name="From"/> and <paramref name="To"/> are the first and last dates to search.
/// </summary>
public record ExamOptionsRequest(
    Guid OfferingId,
    int DurationMinutes,
    HallType VenueType,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<DayOfWeek>? Days = null,
    int SeatMarginPercent = 0);

/// <summary>One room of an exam, with the index range seated in it.</summary>
/// <param name="UsableSeats">Seats for students: the capacity less the seat margin.</param>
public record ExamRoomDto(
    Guid HallId,
    string HallName,
    string BuildingName,
    int Capacity,
    int UsableSeats,
    string? FirstIndex,
    string? LastIndex,
    int StudentCount);

/// <param name="Score">Higher is better, 0 to 100. The first option is the best fit.</param>
public record ExamOptionDto(
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    int Score,
    IReadOnlyList<string> Reasons,
    int TotalSeats,
    bool OneBuilding,
    IReadOnlyList<ExamRoomDto> Rooms);

/// <param name="Students">Student accounts in the batch.</param>
/// <param name="MissingIndexNumbers">Students with no index number; they are not seated.</param>
public record ExamOptionsDto(
    Guid OfferingId,
    string SubjectCode,
    string BatchName,
    int Students,
    int MissingIndexNumbers,
    IReadOnlyList<ExamOptionDto> Options);

/// <summary>POST /api/v1/exams: book one of the options, with the rooms that were reviewed.</summary>
public record BookExamRequest(
    Guid OfferingId,
    int DurationMinutes,
    HallType VenueType,
    DateOnly Date,
    TimeOnly StartTime,
    IReadOnlyList<Guid> HallIds,
    int SeatMarginPercent = 0);

/// <summary>PUT /api/v1/exams/{id}: move the exam to another time and rooms (from a new options search).</summary>
public record MoveExamRequest(DateOnly Date, TimeOnly StartTime, IReadOnlyList<Guid> HallIds);

public record ExamDto(
    Guid Id,
    Guid OfferingId,
    Guid SemesterId,
    string SubjectCode,
    string SubjectName,
    Guid BatchId,
    string BatchName,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    int DurationMinutes,
    HallType VenueType,
    int SeatMarginPercent,
    ExamBookingStatus Status,
    string? CancelReason,
    int SeatedStudents,
    int TotalSeats,
    int MissingIndexNumbers,
    IReadOnlyList<ExamRoomDto> Rooms,
    DateTimeOffset CreatedAt);

/// <param name="UnseatedStudents">Names of students with no index number, who were not seated.</param>
public record ExamBookedDto(ExamDto Exam, IReadOnlyList<string> UnseatedStudents);

public record ExamSummaryDto(
    Guid Id,
    Guid OfferingId,
    string SubjectCode,
    string SubjectName,
    string BatchName,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    int DurationMinutes,
    HallType VenueType,
    int RoomCount,
    int SeatedStudents,
    ExamBookingStatus Status);

/// <summary>GET /api/v1/exams?semesterId=&amp;offeringId=&amp;status=</summary>
public class ExamQuery : PageQuery
{
    public Guid? SemesterId { get; set; }
    public Guid? OfferingId { get; set; }
    public ExamBookingStatus? Status { get; set; }
}
