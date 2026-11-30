namespace Timetable.Domain.Timetable;

/// <summary>
/// The weekly pattern a coordinator creates, for example "Monday 08:15–10:15, Hall 03".
/// </summary>
public sealed class Session
{
    public Session(
        Guid id,
        Guid offeringId,
        Guid allocationId,
        Guid hallId,
        DayOfWeek dayOfWeek,
        TimeOnly startTime,
        TimeOnly endTime,
        SessionType sessionType,
        Recurrence recurrence,
        SessionSource source = SessionSource.Timetable,
        DateOnly? onceDate = null)
    {
        if (endTime <= startTime)
        {
            throw new ArgumentException("A session must end after it starts.", nameof(endTime));
        }

        if (TeachingDayRules.StartsTooEarly(startTime))
        {
            throw new ArgumentException(
                $"A session cannot start before {TeachingDayRules.DayStart:HH\\:mm}.",
                nameof(startTime));
        }

        if (TeachingDayRules.OverlapsLunch(startTime, endTime))
        {
            throw new ArgumentException(
                $"A session cannot overlap the lunch interval " +
                $"({TeachingDayRules.LunchStart:HH\\:mm}–{TeachingDayRules.LunchEnd:HH\\:mm}).",
                nameof(startTime));
        }

        if (sessionType == SessionType.Lecture &&
            !TeachingDayRules.IsAllowedLectureLength(endTime - startTime))
        {
            throw new ArgumentException("A lecture must last 1 hour or 2 hours.", nameof(endTime));
        }

        if (recurrence == Recurrence.Once && onceDate?.DayOfWeek != dayOfWeek)
        {
            throw new ArgumentException(
                "A one-off session needs a date that falls on its day of the week.",
                nameof(onceDate));
        }

        if (recurrence != Recurrence.Once && onceDate is not null)
        {
            throw new ArgumentException(
                "Only a one-off session can have a date.", nameof(onceDate));
        }

        Id = id;
        OfferingId = offeringId;
        AllocationId = allocationId;
        HallId = hallId;
        DayOfWeek = dayOfWeek;
        StartTime = startTime;
        EndTime = endTime;
        SessionType = sessionType;
        Recurrence = recurrence;
        Source = source;
        OnceDate = onceDate;
    }

    public Guid Id { get; }

    public Guid OfferingId { get; }

    public Guid AllocationId { get; }

    public Guid HallId { get; }

    public DayOfWeek DayOfWeek { get; }

    public TimeOnly StartTime { get; }

    public TimeOnly EndTime { get; }

    public SessionType SessionType { get; }

    public Recurrence Recurrence { get; }

    public SessionSource Source { get; }

    /// <summary>The single class date. Set only when <see cref="Recurrence"/> is Once.</summary>
    public DateOnly? OnceDate { get; }
}
