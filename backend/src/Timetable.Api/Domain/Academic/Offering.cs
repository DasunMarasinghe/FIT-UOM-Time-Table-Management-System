using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Academic;

/// <summary>One subject taught to one batch in one semester.</summary>
public class Offering : BaseEntity
{
    public Guid SemesterId { get; set; }
    public Guid SubjectId { get; set; }
    public Guid BatchId { get; set; }
    public int ExpectedStudents { get; set; }

    public Semester Semester { get; set; } = null!;
    public Subject Subject { get; set; } = null!;
    public Batch Batch { get; set; } = null!;
}
