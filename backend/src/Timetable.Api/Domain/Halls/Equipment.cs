using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Halls;

/// <summary>A kind of equipment, e.g. "Projector".</summary>
public class Equipment : BaseEntity
{
    public string Name { get; set; } = string.Empty;
}

/// <summary>How many of one kind of equipment a hall has, and their condition.</summary>
public class HallEquipment : BaseEntity
{
    public Guid HallId { get; set; }
    public Guid EquipmentId { get; set; }
    public int Quantity { get; set; } = 1;
    public EquipmentCondition Condition { get; set; } = EquipmentCondition.Working;

    public Hall Hall { get; set; } = null!;
    public Equipment Equipment { get; set; } = null!;
}
