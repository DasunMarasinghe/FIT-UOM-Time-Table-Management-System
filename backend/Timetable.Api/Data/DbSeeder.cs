using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Data.Seed;
using Timetable.Api.Models;

namespace Timetable.Api.Data;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Lecturer = "Lecturer";
    public const string Student = "Student";
    public const string Coordinator = "Coordinator";
    public const string HallManager = "HallManager";
    public const string StudentRep = "StudentRep";

    public static readonly string[] All = [Admin, Coordinator, Lecturer, HallManager, StudentRep, Student];
}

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
    }

    private static async Task EnsureUserAsync(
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
            return;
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
            return;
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
    }
}
