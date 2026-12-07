using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Academic;

public class Batch : BaseEntity
{
    /// <summary>Display name, e.g. "IT 2024 Batch".</summary>
    public string Name { get; set; } = string.Empty;
    public Guid DegreeProgrammeId { get; set; }
    public int IntakeYear { get; set; }
    public int Size { get; set; }

    public DegreeProgramme DegreeProgramme { get; set; } = null!;
    public ICollection<Offering> Offerings { get; set; } = [];
}
