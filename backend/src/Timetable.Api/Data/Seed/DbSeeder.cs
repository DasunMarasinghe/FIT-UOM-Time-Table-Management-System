using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Data;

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

        foreach (var role in Roles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        await EnsureUserAsync(
            userManager, logger,
            configuration["Seed:AdminEmail"], configuration["Seed:AdminPassword"],
            "System Administrator", Roles.Admin, batchId: null);

        // Only link the student to a batch that exists (AcademicSeeder may not have run).
        var batchId = await db.Batches.AnyAsync(b => b.Id == DevStudentBatchId)
            ? DevStudentBatchId
            : (Guid?)null;

        await EnsureUserAsync(
            userManager, logger,
            configuration["Seed:StudentEmail"], configuration["Seed:StudentPassword"],
            "Sample Student", Roles.Student, batchId);

        var lecturer = await EnsureUserAsync(
            userManager, logger,
            configuration["Seed:LecturerEmail"], configuration["Seed:LecturerPassword"],
            DevLecturerName, Roles.Lecturer, batchId: null);

        if (lecturer is not null)
        {
            await LinkDevLecturerAsync(db, lecturer.Id, logger);
        }

        // HallsSeeder makes this account the manager of the sample buildings.
        await EnsureUserAsync(
            userManager, logger,
            configuration["Seed:HallManagerEmail"], configuration["Seed:HallManagerPassword"],
            "Sample Hall Manager", Roles.HallManager, batchId: null);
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

        var result = await userManager.CreateAsync(user, password);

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
}
