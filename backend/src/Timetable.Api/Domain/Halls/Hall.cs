using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Halls;

/// <summary>A lecture hall or computer lab where classes are held.</summary>
public class Hall : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public Guid BuildingId { get; set; }
    public int Capacity { get; set; }
    public HallType HallType { get; set; }

    public Building Building { get; set; } = null!;
    public ICollection<HallEquipment> Equipment { get; set; } = [];
    public ICollection<HallAvailability> Availability { get; set; } = [];
    public ICollection<HallMaintenance> Maintenance { get; set; } = [];
}
