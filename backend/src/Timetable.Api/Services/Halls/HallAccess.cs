using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Data;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Services.Halls;

/// <summary>
/// Who may change a hall (the plan's CanManageHall rule). Administrators may change anything,
/// and coordinators may also record maintenance anywhere. A hall manager may change only the
/// halls, equipment, opening hours and maintenance of buildings they manage
/// (<c>buildings.manager_id</c>), and may not move a hall into a building they do not manage.
/// Reading is open to everyone signed in, so these checks are for changes only.
///
/// A record that does not exist passes the check, so that the service can answer 404.
/// </summary>
public sealed class HallAccess(ApplicationDbContext db, UserManager<ApplicationUser> users)
{
    /// <param name="coordinatorsToo">True where coordinators may act on any hall (maintenance).</param>
    public async Task EnsureCanChangeHallAsync(
        ClaimsPrincipal user, Guid hallId, bool coordinatorsToo, CancellationToken ct)
    {
        if (Unrestricted(user, coordinatorsToo))
        {
            return;
        }

        var hall = await db.Halls.AsNoTracking()
            .Where(h => h.Id == hallId)
            .Select(h => new { h.Building.ManagerId })
            .FirstOrDefaultAsync(ct);

        if (hall is not null && !IsManager(user, hall.ManagerId))
        {
            throw new NotYourHallException();
        }
    }

    /// <summary>Also the check for adding a hall to a building, or moving a hall into one.</summary>
    public async Task EnsureCanChangeBuildingAsync(ClaimsPrincipal user, Guid buildingId, CancellationToken ct)
    {
        if (Unrestricted(user, coordinatorsToo: false))
        {
            return;
        }

        var building = await db.Buildings.AsNoTracking()
            .Where(b => b.Id == buildingId)
            .Select(b => new { b.ManagerId })
            .FirstOrDefaultAsync(ct);

        if (building is not null && !IsManager(user, building.ManagerId))
        {
            throw new NotYourHallException("You can only change buildings, and halls in buildings, that you manage.");
        }
    }

    /// <summary>A hall manager may add a building only if they are its manager.</summary>
    public Task EnsureCanCreateBuildingAsync(ClaimsPrincipal user, string? managerId, CancellationToken ct)
    {
        if (!Unrestricted(user, coordinatorsToo: false) && !IsManager(user, managerId))
        {
            throw new NotYourHallException("A building you add must have you as its manager.");
        }

        return Task.CompletedTask;
    }

    /// <summary>Checks the hall of a maintenance record, and the hall it is being moved to if any.</summary>
    public async Task EnsureCanChangeMaintenanceAsync(
        ClaimsPrincipal user, Guid maintenanceId, Guid? newHallId, CancellationToken ct)
    {
        if (Unrestricted(user, coordinatorsToo: true))
        {
            return;
        }

        var hallId = await db.HallMaintenance.AsNoTracking()
            .Where(m => m.Id == maintenanceId)
            .Select(m => (Guid?)m.HallId)
            .FirstOrDefaultAsync(ct);

        if (hallId is { } current)
        {
            await EnsureCanChangeHallAsync(user, current, coordinatorsToo: true, ct);
        }

        if (newHallId is { } moved)
        {
            await EnsureCanChangeHallAsync(user, moved, coordinatorsToo: true, ct);
        }
    }

    private static bool Unrestricted(ClaimsPrincipal user, bool coordinatorsToo) =>
        user.IsInRole(Roles.Admin) || (coordinatorsToo && user.IsInRole(Roles.Coordinator));

    private bool IsManager(ClaimsPrincipal user, string? managerId) =>
        managerId is not null && managerId == users.GetUserId(user);
}
