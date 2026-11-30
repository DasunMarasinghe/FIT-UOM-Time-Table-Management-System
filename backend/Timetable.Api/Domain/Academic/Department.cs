using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Academic;

public class Department : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    public ICollection<DegreeProgramme> DegreeProgrammes { get; set; } = [];
    public ICollection<Subject> Subjects { get; set; } = [];
    public ICollection<Lecturer> Lecturers { get; set; } = [];
}
