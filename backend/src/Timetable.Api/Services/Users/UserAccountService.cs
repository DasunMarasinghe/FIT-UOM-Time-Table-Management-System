using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Timetable.Api.Common.Errors;
using Timetable.Api.Contracts.Users;
using Timetable.Api.Data;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Auth;

namespace Timetable.Api.Services.Users;

/// <summary>
/// Changes to existing accounts (Member 1): edit, deactivate, reactivate and delete. An admin
/// cannot take their own access away, so there is always someone left who can manage accounts.
/// </summary>
public sealed class UserAccountService(
    ApplicationDbContext db,
    UserManager<ApplicationUser> userManager,
    IKeycloakAdminClient keycloakAdmin,
    IOptions<KeycloakOptions> keycloakOptions)
{
    /// <summary>The index number as it is stored (trimmed, capital letter), or null when empty.</summary>
    public static string? CleanIndexNumber(string? indexNumber) =>
        string.IsNullOrWhiteSpace(indexNumber) ? null : indexNumber.Trim().ToUpperInvariant();

    /// <summary>409 INDEX_NUMBER_USED when another account already has this index number.</summary>
    public async Task EnsureIndexNumberFreeAsync(string? indexNumber, string? exceptUserId, CancellationToken ct)
    {
        if (indexNumber is not null &&
            await db.Users.AnyAsync(u => u.IndexNumber == indexNumber && u.Id != exceptUserId, ct))
        {
            throw new ConflictException("INDEX_NUMBER_USED", "Index number already used",
                $"Another account already has the index number {indexNumber}.");
        }
    }

    public async Task UpdateAsync(string actorId, string id, UpdateUserRequest request, CancellationToken ct)
    {
        var user = await LoadAsync(id);
        var before = await userManager.GetRolesAsync(user);
        var after = Roles.Complete(request.Roles);
        var removed = before.Except(after).ToList();
        if (removed.Contains(Roles.Admin))
        {
            EnsureNotSelf(actorId, id, "remove your own Administrator role");
        }

        if (keycloakOptions.Value.Enabled && after.Contains(Roles.Admin) && !before.Contains(Roles.Admin)
            && user.KeycloakId is { } subject)
        {
            await WithKeycloakAsync(async () => { await keycloakAdmin.EnsureAdminOtpAsync(subject, ct); },
                "Administrator enrollment could not be set up.");
        }

        var student = after.Any(Roles.IsStudent);
        var indexNumber = student ? CleanIndexNumber(request.IndexNumber) : null;
        await EnsureIndexNumberFreeAsync(indexNumber, id, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        user.FullName = request.FullName.Trim();
        user.BatchId = student ? request.BatchId : null;
        user.IndexNumber = indexNumber;
        ThrowIfFailed(await userManager.UpdateAsync(user));

        // Only the differences, so the audit log shows exactly what was added and removed.
        ThrowIfFailed(await userManager.RemoveFromRolesAsync(user, removed));
        ThrowIfFailed(await userManager.AddToRolesAsync(user, after.Except(before)));

        if (removed.Contains(Roles.Lecturer)) await UnlinkLecturerAsync(id, ct);
        if (removed.Contains(Roles.HallManager)) await ReleaseBuildingsAsync(id, ct);
        await db.SaveChangesAsync(ct);

        await transaction.CommitAsync(ct);
    }

    /// <summary>A deactivated person cannot sign in, but everything they did stays on record.</summary>
    public async Task SetActiveAsync(string actorId, string id, bool active, CancellationToken ct)
    {
        var user = await LoadAsync(id);
        if (user.IsActive == active) return;
        if (!active) EnsureNotSelf(actorId, id, "deactivate your own account");

        if (keycloakOptions.Value.Enabled && user.KeycloakId is { } keycloakId)
        {
            await WithKeycloakAsync(() => keycloakAdmin.SetEnabledAsync(keycloakId, active, ct), "The account was not changed.");
        }

        user.DeactivatedAt = active ? null : DateTimeOffset.UtcNow;
        ThrowIfFailed(await userManager.UpdateAsync(user));
    }

    /// <summary>
    /// Deletes an account that has done nothing yet, e.g. one made by mistake. 409 IN_USE when
    /// requests, approvals, class changes or CA exams carry its name: deactivate it instead.
    /// </summary>
    public async Task DeleteAsync(string actorId, string id, CancellationToken ct)
    {
        var user = await LoadAsync(id);
        EnsureNotSelf(actorId, id, "delete your own account");

        // Soft-deleted rows still refer to the account, so they count too.
        var hasHistory =
            await db.ClassRequests.IgnoreQueryFilters().AnyAsync(r => r.RequestedByUserId == id, ct) ||
            await db.ApprovalRecords.IgnoreQueryFilters().AnyAsync(a => a.ApproverUserId == id, ct) ||
            await db.SessionChanges.IgnoreQueryFilters().AnyAsync(c => c.ChangedByUserId == id, ct) ||
            await db.ExamBookings.IgnoreQueryFilters().AnyAsync(e => e.RequestedByUserId == id, ct);
        if (hasHistory)
        {
            throw new InUseException(
                $"{user.FullName} has made requests or timetable changes that must stay on record. Deactivate the account instead.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        await UnlinkLecturerAsync(id, ct);
        await ReleaseBuildingsAsync(id, ct);
        await db.SaveChangesAsync(ct);
        ThrowIfFailed(await userManager.DeleteAsync(user));

        // Last, so if Keycloak fails nothing is deleted here either.
        if (keycloakOptions.Value.Enabled && user.KeycloakId is { } keycloakId)
        {
            await WithKeycloakAsync(() => keycloakAdmin.DeleteUserAsync(keycloakId, ct), "The account was not deleted.");
        }

        await transaction.CommitAsync(ct);
    }

    private async Task<ApplicationUser> LoadAsync(string id) =>
        await userManager.FindByIdAsync(id)
        ?? throw new RecordNotFoundException("User not found", $"User {id} does not exist.");

    private async Task UnlinkLecturerAsync(string userId, CancellationToken ct)
    {
        foreach (var lecturer in await db.Lecturers.Where(l => l.UserId == userId).ToListAsync(ct))
        {
            lecturer.UserId = null;
        }
    }

    private async Task ReleaseBuildingsAsync(string userId, CancellationToken ct)
    {
        foreach (var building in await db.Buildings.Where(b => b.ManagerId == userId).ToListAsync(ct))
        {
            building.ManagerId = null;
        }
    }

    private static void EnsureNotSelf(string actorId, string id, string action)
    {
        if (actorId == id)
        {
            throw new ConflictException("OWN_ACCOUNT", "This is your own account",
                $"You cannot {action}. Ask another administrator.");
        }
    }

    private static async Task WithKeycloakAsync(Func<Task> call, string consequence)
    {
        try
        {
            await call();
        }
        catch (KeycloakUserException ex)
        {
            throw new ServiceUnavailableException("KEYCLOAK_UNAVAILABLE", "Keycloak is not available",
                $"{consequence} {ex.Message}");
        }
    }

    private static void ThrowIfFailed(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "Could not save the account: " + string.Join("; ", result.Errors.Select(e => e.Description)));
        }
    }
}
