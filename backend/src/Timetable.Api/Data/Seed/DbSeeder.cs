using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Timetable.Api.Data;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Auth;

namespace Timetable.Api.Data.Seed;

public static class DbSeeder
{
    /// <summary>The batch the development student is placed in (seeded by AcademicSeeder).</summary>
    public static readonly Guid DevStudentBatchId = SeedIds.For("batch:IT:2024");

    public static async Task SeedAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();

        var roleManager = scope.ServiceProvider
            .GetRequiredService<RoleManager<IdentityRole>>();
        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();
        var db = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();
        var configuration = scope.ServiceProvider
            .GetRequiredService<IConfiguration>();
        var logger = scope.ServiceProvider
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger(nameof(DbSeeder));
        var keycloak = KeycloakSeeding.From(scope.ServiceProvider, logger);

        await EnsureRolesAsync(roleManager);

        await EnsureUserAsync(
            userManager, keycloak, logger,
            configuration["Seed:AdminEmail"], configuration["Seed:AdminPassword"],
            "System Administrator", Roles.Admin, batchId: null);

        // Only link the student to a batch that exists (AcademicSeeder may not have run).
        var batchId = await db.Batches.AnyAsync(b => b.Id == DevStudentBatchId)
            ? DevStudentBatchId
            : (Guid?)null;

        await EnsureUserAsync(
            userManager, keycloak, logger,
            configuration["Seed:StudentEmail"], configuration["Seed:StudentPassword"],
            "Sample Student", Roles.Student, batchId);

        var lecturer = await EnsureUserAsync(
            userManager, keycloak, logger,
            configuration["Seed:LecturerEmail"], configuration["Seed:LecturerPassword"],
            DevLecturerName, Roles.Lecturer, batchId: null);

        if (lecturer is not null)
        {
            await LinkDevLecturerAsync(db, lecturer.Id, logger);
        }

        // HallsSeeder makes this account the manager of the sample buildings.
        await EnsureUserAsync(
            userManager, keycloak, logger,
            configuration["Seed:HallManagerEmail"], configuration["Seed:HallManagerPassword"],
            "Sample Hall Manager", Roles.HallManager, batchId: null);
    }

    /// <summary>
    /// Outside Development: creates the roles and, while the system has no administrator, the first
    /// one from FirstAdmin:Email and FirstAdmin:Password. It never changes an existing account, so
    /// the settings can be removed once that administrator has signed in and changed the password.
    /// </summary>
    public static async Task SeedFirstAdminAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;
        var userManager = provider.GetRequiredService<UserManager<ApplicationUser>>();
        var configuration = provider.GetRequiredService<IConfiguration>();
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(DbSeeder));

        await EnsureRolesAsync(provider.GetRequiredService<RoleManager<IdentityRole>>());

        if ((await userManager.GetUsersInRoleAsync(Roles.Admin)).Count > 0)
        {
            return;
        }

        var email = configuration["FirstAdmin:Email"]?.Trim();
        var password = configuration["FirstAdmin:Password"];
        if (string.IsNullOrEmpty(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning(
                "There is no administrator yet. Set FirstAdmin:Email and FirstAdmin:Password and restart to create one.");
            return;
        }

        if (await userManager.FindByEmailAsync(email) is not null)
        {
            logger.LogWarning("FirstAdmin:Email belongs to an existing account that is not an administrator; skipping it.");
            return;
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = "System Administrator",
        };

        // With Keycloak, Keycloak keeps the password, as a temporary one to change at the first sign-in.
        var keycloak = KeycloakSeeding.From(provider, logger);
        if (keycloak.Enabled)
        {
            user.KeycloakId = await keycloak.EnsureAccountAsync(email, user.FullName, password, temporaryPassword: true);
            if (user.KeycloakId is null)
            {
                return;
            }
        }

        // Both steps or neither: an account left without its role would block the next attempt.
        var db = provider.GetRequiredService<ApplicationDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        ThrowIfFailed(keycloak.Enabled ? await userManager.CreateAsync(user) : await userManager.CreateAsync(user, password));
        ThrowIfFailed(await userManager.AddToRoleAsync(user, Roles.Admin));
        await transaction.CommitAsync();

        logger.LogInformation("Created the first administrator account.");

        static void ThrowIfFailed(IdentityResult result)
        {
            if (!result.Succeeded)
            {
                throw new InvalidOperationException("Could not create the first administrator: " +
                    string.Join("; ", result.Errors.Select(e => e.Description)));
            }
        }
    }

    private static async Task EnsureRolesAsync(RoleManager<IdentityRole> roleManager)
    {
        foreach (var role in Roles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }
    }

    /// <summary>
    /// The seeded lecturer record (AcademicSeeder) the development lecturer account signs in as.
    /// Dr. Wijesinghe teaches the sample timetable's IN2111 classes, so the dashboard has data.
    /// </summary>
    public const string DevLecturerName = "Kasun Wijesinghe";

    public static readonly Guid DevLecturerId = SeedIds.For($"lecturer:{DevLecturerName}");

    private static async Task LinkDevLecturerAsync(ApplicationDbContext db, string userId, ILogger logger)
    {
        // Only a record that exists and is not linked yet (AcademicSeeder may not have run,
        // or someone may have linked it to another account by hand).
        var record = await db.Lecturers.SingleOrDefaultAsync(l => l.Id == DevLecturerId);
        if (record is null || record.UserId is not null ||
            await db.Lecturers.AnyAsync(l => l.UserId == userId))
        {
            return;
        }

        record.UserId = userId;
        await db.SaveChangesAsync();
        logger.LogInformation("Linked the development lecturer account to {Lecturer}.", record.FullName);
    }

    private static async Task<ApplicationUser?> EnsureUserAsync(
        UserManager<ApplicationUser> userManager,
        KeycloakSeeding keycloak,
        ILogger logger,
        string? email,
        string? password,
        string fullName,
        string role,
        Guid? batchId)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning(
                "Seed email or password for the development {Role} user is not set; skipping it.", role);
            return null;
        }

        var existing = await userManager.FindByEmailAsync(email);
        if (existing is not null)
        {
            // Students created before batches were seeded get their batch now.
            if (batchId is not null && existing.BatchId is null)
            {
                existing.BatchId = batchId;
                await userManager.UpdateAsync(existing);
            }

            // Accounts made before Keycloak was enabled get their Keycloak account now.
            if (keycloak.Enabled && existing.KeycloakId is null)
            {
                existing.KeycloakId = await keycloak.EnsureAccountAsync(email, fullName, password, temporaryPassword: false);
                if (existing.KeycloakId is not null)
                {
                    await userManager.UpdateAsync(existing);
                }
            }
            return existing;
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName,
            BatchId = batchId,
        };

        if (keycloak.Enabled)
        {
            user.KeycloakId = await keycloak.EnsureAccountAsync(email, fullName, password, temporaryPassword: false);
        }

        // With Keycloak the password lives only there.
        var result = keycloak.Enabled
            ? await userManager.CreateAsync(user)
            : await userManager.CreateAsync(user, password);

        if (!result.Succeeded)
        {
            var errors = string.Join("; ", result.Errors.Select(e => e.Description));
            throw new InvalidOperationException(
                $"Could not create the development {role} user: {errors}");
        }

        await userManager.AddToRoleAsync(user, role);

        logger.LogInformation("Created development {Role} user {Email}.", role, email);
        return user;
    }

    /// <summary>Creates seed accounts in Keycloak too, when it is enabled. A Keycloak problem is logged, not fatal.</summary>
    private sealed class KeycloakSeeding(IKeycloakAdminClient? client, ILogger logger)
    {
        public bool Enabled => client is not null;

        public static KeycloakSeeding From(IServiceProvider services, ILogger logger) =>
            new(services.GetRequiredService<IOptions<KeycloakOptions>>().Value.Enabled
                ? services.GetRequiredService<IKeycloakAdminClient>()
                : null, logger);

        /// <summary>The Keycloak id for this email, creating the account if needed; null if Keycloak failed.</summary>
        public async Task<string?> EnsureAccountAsync(string email, string fullName, string password, bool temporaryPassword)
        {
            try
            {
                return await client!.FindUserIdByEmailAsync(email)
                       ?? await client.CreateUserAsync(email, fullName, password, temporaryPassword);
            }
            catch (KeycloakUserException ex)
            {
                logger.LogWarning("Could not create the Keycloak account for {Email}: {Message}", email, ex.Message);
                return null;
            }
        }
    }
}
