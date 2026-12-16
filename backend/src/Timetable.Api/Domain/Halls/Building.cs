using Timetable.Api.Domain.Common;

namespace Timetable.Api.Domain.Halls;

public class Building : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Location { get; set; }

    /// <summary>
    /// The hall manager responsible for this building's halls (ASP.NET Identity user id).
    /// HallAccess checks it: a hall manager may change only the halls of buildings they manage.
    /// </summary>
    public string? ManagerId { get; set; }

    public ICollection<Hall> Halls { get; set; } = [];
}
