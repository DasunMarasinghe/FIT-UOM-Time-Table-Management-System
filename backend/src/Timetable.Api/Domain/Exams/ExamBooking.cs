using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Common;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Domain.Timetable;

namespace Timetable.Api.Domain.Exams;

// Stored in the database and sent in JSON as UPPER_SNAKE strings (SCHEDULED, CANCELLED).

public enum ExamBookingStatus { Scheduled, Cancelled }

/// <summary>
/// A continuous-assessment (CA) exam for one offering (Member 2): one time, one or more rooms,
/// and the batch seated across them by index number (see <see cref="ExamRoom"/>).
/// </summary>
public class ExamBooking : BaseEntity
{
    public Guid OfferingId { get; set; }

    /// <summary>The one-off session that books the rooms in the timetable; null until it is booked.</summary>
    public Guid? SessionId { get; set; }

    /// <summary>UTC.</summary>
    public DateTimeOffset StartsAt { get; set; }

    /// <summary>UTC.</summary>
    public DateTimeOffset EndsAt { get; set; }

    /// <summary>60, 90 or 120.</summary>
    public int DurationMinutes { get; set; }

    /// <summary>Lecture halls or computer labs: every room of the exam is of this type.</summary>
    public HallType VenueType { get; set; }

    /// <summary>The share of seats kept empty in each room, 0 to 50.</summary>
    public int SeatMarginPercent { get; set; }

    public ExamBookingStatus Status { get; set; } = ExamBookingStatus.Scheduled;

    /// <summary>The Identity user who booked it (the allocated lecturer or a coordinator).</summary>
    public string RequestedByUserId { get; set; } = string.Empty;

    /// <summary>Why it was cancelled, shown to the students and the lecturer.</summary>
    public string? CancelReason { get; set; }

    public Offering Offering { get; set; } = null!;
    public Session? Session { get; set; }
    public ICollection<ExamRoom> Rooms { get; set; } = [];
}

/// <summary>
/// One room of a CA exam and the continuous range of index numbers seated in it,
/// e.g. LAB2, 244061L–244120D, 60 students.
/// </summary>
public class ExamRoom : BaseEntity
{
    public Guid ExamBookingId { get; set; }

    public Guid HallId { get; set; }

    /// <summary>The class row that holds the room in the timetable; null until it is booked.</summary>
    public Guid? OccurrenceId { get; set; }

    /// <summary>The first index number seated in this room, e.g. 244061L.</summary>
    public string FirstIndex { get; set; } = string.Empty;

    /// <summary>The last index number seated in this room, e.g. 244120D.</summary>
    public string LastIndex { get; set; } = string.Empty;

    public int StudentCount { get; set; }

    /// <summary>The room's capacity when the exam was booked.</summary>
    public int Capacity { get; set; }

    public ExamBooking ExamBooking { get; set; } = null!;
    public Hall Hall { get; set; } = null!;
    public Occurrence? Occurrence { get; set; }
}
