using Timetable.Domain.Timetable;

namespace Timetable.Api.Contracts.Me;

/// <summary>
/// One class on the public display (screen 33). Anyone can read it, so it deliberately has no
/// lecturer names, no change reasons and no ids of people.
/// </summary>
public record PublicClassDto(
    TimeOnly StartTime,
    TimeOnly EndTime,
    string SubjectCode,
    string SubjectName,
    SessionType SessionType,
    string BatchName,
    int? GroupNumber,
    string HallName,
    bool IsOnline,
    OccurrenceStatus Status);

public record PublicTimetableDto(DateOnly Date, DateTimeOffset UpdatedAt, IReadOnlyList<PublicClassDto> Classes);
