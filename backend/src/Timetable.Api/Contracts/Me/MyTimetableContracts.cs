using Timetable.Api.Domain.Changes;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Contracts.Me;

/// <summary>Whose classes "my timetable" shows.</summary>
public enum TimetableView
{
    /// <summary>The account has no batch, lecturer record or managed hall.</summary>
    None,
    Batch,
    Lecturer,
    Halls,
}

/// <summary>What happened to a class: where it was, and the latest reason given.</summary>
public record ClassChangeNoteDto(
    SessionChangeType Type,
    string Reason,
    DateOnly PreviousDate,
    TimeOnly PreviousStartTime,
    TimeOnly PreviousEndTime,
    string PreviousHallName,
    DateTimeOffset ChangedAt);

public record MyClassDto(
    Guid OccurrenceId,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string SubjectCode,
    string SubjectName,
    SessionType SessionType,
    SessionSource Source,
    Guid BatchId,
    string BatchName,
    int? GroupNumber,
    string LecturerName,
    string HallName,
    bool IsOnline,
    OccurrenceStatus Status,
    bool ChangedRecently,
    ClassChangeNoteDto? Change);

public record MyDayDto(DateOnly Date, IReadOnlyList<MyClassDto> Classes);

/// <summary>GET /api/v1/me/timetable: one week, Monday to Friday.</summary>
/// <param name="MovedAway">Classes that were in this week but have been moved out of it.</param>
public record MyTimetableDto(
    TimetableView View,
    DateOnly WeekStart,
    IReadOnlyList<MyDayDto> Days,
    IReadOnlyList<MyClassDto> MovedAway);

/// <summary>The lecturer and student home screens.</summary>
/// <param name="ClassesThisWeek">Not counting cancelled classes.</param>
/// <param name="ChangesThisWeek">This week's cancelled, moved and moved-away classes.</param>
public record PersonalDashboardDto(
    DateOnly Today,
    IReadOnlyList<MyClassDto> TodayClasses,
    MyClassDto? NextClass,
    int ClassesThisWeek,
    double HoursThisWeek,
    IReadOnlyList<MyClassDto> ChangesThisWeek,
    int PendingRequests,
    int RequestsNeedingNewTime,
    int UnreadNotifications);
