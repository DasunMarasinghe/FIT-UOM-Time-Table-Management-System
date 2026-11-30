using Timetable.Application.Timetable;
using Timetable.Application.Timetable.Clashes;
using Timetable.Domain.Timetable;

namespace Timetable.UnitTests.Timetable;

internal static class TestData
{
    public static readonly Guid HallA = Guid.NewGuid();
    public static readonly Guid HallB = Guid.NewGuid();
    public static readonly Guid LecturerA = Guid.NewGuid();
    public static readonly Guid LecturerB = Guid.NewGuid();
    public static readonly Guid BatchA = Guid.NewGuid();
    public static readonly Guid BatchB = Guid.NewGuid();

    public static readonly DateOnly Monday = new(2027, 1, 4);

    public static DateTimeOffset At(string time, DateOnly? date = null) =>
        SriLankaTime.ToUtc(date ?? Monday, TimeOnly.Parse(time));

    /// <summary>A class that uses Hall A, Lecturer A and Batch A.</summary>
    public static ProposedClass Proposed(string start, string end, DateOnly? date = null) => new()
    {
        SubjectCode = "IN2101",
        HallId = HallA,
        LecturerId = LecturerA,
        BatchId = BatchA,
        StartsAt = At(start, date),
        EndsAt = At(end, date)
    };

    /// <summary>The same class moved to resources nothing else here uses.</summary>
    public static ProposedClass WithOtherResources(this ProposedClass proposed) =>
        proposed with { HallId = HallB, LecturerId = LecturerB, BatchId = BatchB };

    /// <summary>A saved class that uses Hall A, Lecturer A and Batch A.</summary>
    public static ScheduledClass Saved(string start, string end, DateOnly? date = null) => new(
        Guid.NewGuid(),
        "IN2103",
        HallA,
        LecturerA,
        BatchA,
        At(start, date),
        At(end, date));
}
