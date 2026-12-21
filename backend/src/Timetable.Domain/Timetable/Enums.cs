namespace Timetable.Domain.Timetable;

public enum Recurrence
{
    Weekly,
    OddWeeks,
    EvenWeeks,
    Once
}

public enum SessionType
{
    Lecture,
    Lab,
    Tutorial
}

public enum SessionSource
{
    Timetable,
    Extra,
    Makeup,
    Revision,

    /// <summary>
    /// A CA exam booked by the exam planner (Member 2).
    /// TEMPORARY until Member 3 adds it with the clash and timetable-grid changes.
    /// </summary>
    Exam
}

public enum OccurrenceStatus
{
    Scheduled,
    Cancelled,
    Moved
}
