using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Halls;

/// <summary>A period when a hall cannot be used, e.g. for repairs.</summary>
public class HallMaintenance : BaseEntity
{
    public Guid HallId { get; set; }

    /// <summary>UTC.</summary>
    public DateTimeOffset StartsAt { get; set; }

    /// <summary>UTC.</summary>
    public DateTimeOffset EndsAt { get; set; }

    public string Reason { get; set; } = string.Empty;

    /// <summary>The user who recorded it (ASP.NET Identity user id).</summary>
    public string? RecordedBy { get; set; }

    public Hall Hall { get; set; } = null!;
}
