namespace Timetable.Domain.Timetable;

/// <summary>
/// The weekly pattern a coordinator creates, for example "Monday 08:15–10:15, Hall 03".
/// </summary>
public sealed class Session
{
    public const int MaxGroupNumber = 20;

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
        DateOnly? onceDate = null,
        bool isOnline = false,
        int? groupNumber = null)
    {
        foreach (var problem in FindProblems(
                     dayOfWeek, startTime, endTime, sessionType, recurrence, onceDate, groupNumber))
        {
            throw new ArgumentException(problem.Message, problem.Field);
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
        IsOnline = isOnline;
        GroupNumber = groupNumber;
    }

    public Guid Id { get; }

    public Guid OfferingId { get; }

    /// <summary>
    /// The API passes the id of the lecturer teaching the class here, already checked against the
    /// offering's allocations.
    /// </summary>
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

    /// <summary>Online classes need no gap after them.</summary>
    public bool IsOnline { get; }

    /// <summary>The lab or tutorial group (1 = G1). Null means the whole batch.</summary>
    public int? GroupNumber { get; }

    /// <summary>
    /// Every rule a session breaks, with the request field it concerns. Used by the
    /// constructor and by API validation, so both give the same messages.
    /// </summary>
    public static IEnumerable<(string Field, string Message)> FindProblems(
        DayOfWeek dayOfWeek,
        TimeOnly startTime,
        TimeOnly endTime,
        SessionType sessionType,
        Recurrence recurrence,
        DateOnly? onceDate,
        int? groupNumber)
    {
        if (!TeachingDayRules.IsTeachingDay(dayOfWeek))
        {
            yield return (nameof(dayOfWeek), "Classes run from Monday to Friday.");
        }

        if (endTime <= startTime)
        {
            yield return (nameof(endTime), "A session must end after it starts.");
            yield break;
        }

        if (TeachingDayRules.StartsTooEarly(startTime))
        {
            yield return (nameof(startTime),
                $"A session cannot start before {TeachingDayRules.DayStart:HH\\:mm}.");
        }

        if (TeachingDayRules.EndsTooLate(endTime))
        {
            yield return (nameof(endTime),
                $"A session cannot end after {TeachingDayRules.DayEnd:HH\\:mm}.");
        }

        if (TeachingDayRules.OverlapsLunch(startTime, endTime))
        {
            yield return (nameof(startTime),
                $"A session cannot overlap the lunch interval " +
                $"({TeachingDayRules.LunchStart:HH\\:mm}–{TeachingDayRules.LunchEnd:HH\\:mm}).");
        }

        if (TeachingDayRules.OverlapsUnionHour(dayOfWeek, startTime, endTime))
        {
            yield return (nameof(startTime),
                $"A session cannot overlap Guest Talk / Union Hour " +
                $"(Thursday {TeachingDayRules.UnionHourStart:HH\\:mm}–" +
                $"{TeachingDayRules.UnionHourEnd:HH\\:mm}).");
        }

        if (sessionType == SessionType.Lecture &&
            !TeachingDayRules.IsAllowedLectureLength(endTime - startTime))
        {
            yield return (nameof(endTime), "A lecture must last 1 hour or 2 hours.");
        }

        if (recurrence == Recurrence.Once && onceDate?.DayOfWeek != dayOfWeek)
        {
            yield return (nameof(onceDate),
                "A one-off session needs a date that falls on its day of the week.");
        }

        if (recurrence != Recurrence.Once && onceDate is not null)
        {
            yield return (nameof(onceDate), "Only a one-off session can have a date.");
        }

        if (groupNumber is < 1 or > MaxGroupNumber)
        {
            yield return (nameof(groupNumber),
                $"The group number must be between 1 and {MaxGroupNumber}.");
        }
    }
}
