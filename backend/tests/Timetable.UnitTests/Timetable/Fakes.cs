using Timetable.Application.Academic;
using Timetable.Application.Halls;
using Timetable.Application.Timetable;
using Timetable.Domain.Timetable;

namespace Timetable.UnitTests.Timetable;

internal sealed class FakeCalendar(params DateOnly[] dates) : IAcademicCalendar
{
    public Task<IReadOnlyList<DateOnly>> GetClassDatesAsync(
        Guid semesterId,
        DayOfWeek day,
        Recurrence recurrence,
        DateOnly? onceDate = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DateOnly>>(
            onceDate is { } date ? [date] : dates);
}

/// <summary>
/// Filters by time window and shared resource only. It deliberately returns cancelled and
/// excluded classes, so that tests show the clash checker ignores them itself.
/// </summary>
internal sealed class FakeOccurrenceReader : IOccurrenceReader
{
    public List<ScheduledClass> Classes { get; } = [];

    public List<ScheduledClassQuery> Queries { get; } = [];

    public Task<IReadOnlyList<ScheduledClass>> GetScheduledAsync(
        ScheduledClassQuery query,
        CancellationToken cancellationToken = default)
    {
        Queries.Add(query);

        return Task.FromResult<IReadOnlyList<ScheduledClass>>(Classes
            .Where(c => c.StartsAt < query.To && c.EndsAt > query.From)
            .Where(c => query.HallIds.Contains(c.HallId) ||
                        query.LecturerIds.Contains(c.LecturerId) ||
                        query.BatchIds.Contains(c.BatchId))
            .ToList());
    }
}

internal sealed class FakeResourceFacts : IResourceFacts
{
    public Dictionary<Guid, HallFacts> Halls { get; } = new()
    {
        [TestData.HallA] = new("Hall A", 100, new HashSet<Guid>(), [], []),
        [TestData.HallB] = new("Hall B", 100, new HashSet<Guid>(), [], [])
    };

    public Dictionary<Guid, LecturerFacts> Lecturers { get; } = new()
    {
        [TestData.LecturerA] = new("Lecturer A", []),
        [TestData.LecturerB] = new("Lecturer B", [])
    };

    public Task<ResourceFacts> GetAsync(
        IReadOnlySet<Guid> hallIds,
        IReadOnlySet<Guid> lecturerIds,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new ResourceFacts(Halls, Lecturers));
}

internal sealed class FakeWorkload : IWorkloadReader
{
    public TimeSpan Booked { get; set; } = TimeSpan.Zero;

    public TimeSpan Maximum { get; set; } = TimeSpan.FromHours(20);

    public IReadOnlySet<Guid> LastExcluded { get; private set; } = new HashSet<Guid>();

    public Task<IReadOnlyList<LecturerWeekLoad>> GetWeeklyLoadsAsync(
        IReadOnlySet<Guid> lecturerIds,
        IReadOnlySet<DateOnly> weekStarts,
        IReadOnlySet<Guid> excludedOccurrenceIds,
        CancellationToken cancellationToken = default)
    {
        LastExcluded = excludedOccurrenceIds;

        return Task.FromResult<IReadOnlyList<LecturerWeekLoad>>(
            (from lecturer in lecturerIds
             from week in weekStarts
             select new LecturerWeekLoad(lecturer, week, Booked, Maximum)).ToList());
    }
}
