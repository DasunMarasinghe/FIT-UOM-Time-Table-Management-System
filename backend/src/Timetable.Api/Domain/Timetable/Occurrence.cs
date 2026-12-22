using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Common;
using Timetable.Api.Domain.Halls;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Domain.Timetable;

/// <summary>
/// One dated class generated from a <see cref="Session"/> (Member 3). Hall, lecturer, batch
/// and group are copied onto the row so the database exclusion constraints can block clashes.
/// Cancelling, moving or adding a class (Member 5) changes these rows, not the session.
/// </summary>
public class Occurrence : BaseEntity
{
    public Guid SessionId { get; set; }

    /// <summary>The class date in Sri Lanka.</summary>
    public DateOnly Date { get; set; }

    /// <summary>UTC.</summary>
    public DateTimeOffset StartsAt { get; set; }

    /// <summary>UTC.</summary>
    public DateTimeOffset EndsAt { get; set; }

    public Guid HallId { get; set; }

    public Guid LecturerId { get; set; }
    public Guid BatchId { get; set; }

    /// <summary>The lab or tutorial group (1 = G1). Null means the whole batch.</summary>
    public int? GroupNumber { get; set; }

    public bool IsOnline { get; set; }
    public OccurrenceStatus Status { get; set; } = OccurrenceStatus.Scheduled;

    /// <summary>
    /// Set on every room of a CA exam (Member 2). The rooms of one exam run at the same time
    /// with the same lecturer and batch, so the lecturer and batch clash rules (in the database
    /// and in the clash checker) ignore each other's rows that share this value.
    /// </summary>
    public Guid? ExamBookingId { get; set; }

    public Session Session { get; set; } = null!;
    public Lecturer Lecturer { get; set; } = null!;
    public Hall Hall { get; set; } = null!;
    public Batch Batch { get; set; } = null!;
}
