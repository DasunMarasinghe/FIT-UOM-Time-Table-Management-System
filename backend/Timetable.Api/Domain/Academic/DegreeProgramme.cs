using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Academic;

public class DegreeProgramme : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public Guid DepartmentId { get; set; }
    public ProgrammeStatus Status { get; set; } = ProgrammeStatus.Active;

    public Department Department { get; set; } = null!;
    public ICollection<Batch> Batches { get; set; } = [];
}
