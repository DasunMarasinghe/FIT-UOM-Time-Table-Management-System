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
    /// A CA exam booked by the exam planner (Member 2): one class per room, all tagged with the
    /// exam. Rooms of the same exam do not clash with each other, the timetable builder shows the
    /// exam as one block, and it is moved or cancelled only on the CA Exams page.
    /// </summary>
    Exam
}

public enum OccurrenceStatus
{
    Scheduled,
    Cancelled,
    Moved
}
