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
    Revision
}

public enum OccurrenceStatus
{
    Scheduled,
    Cancelled,
    Moved
}
