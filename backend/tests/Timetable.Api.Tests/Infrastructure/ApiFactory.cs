using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Timetable.Api.Data;
using Timetable.Api.Data.Interceptors;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Tests.Infrastructure;

/// <summary>
/// Runs the real API in memory against a private in-memory SQLite database,
/// so the tests never touch your development PostgreSQL database.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminEmail = "admin@test.local";
    public const string AdminPassword = "TestAdmin123";

    public const string Issuer = "Timetable.Api";
    public const string Audience = "Timetable.Client";

    // A fresh random signing key for every test run.
    public static readonly string JwtKey =
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Not "Development", so user secrets and the dev seeding are skipped.
        builder.UseEnvironment("Testing");

        builder.UseSetting("ConnectionStrings:DefaultConnection", "unused-in-tests");
        builder.UseSetting("Jwt:Key", JwtKey);
        builder.UseSetting("Jwt:Issuer", Issuer);
        builder.UseSetting("Jwt:Audience", Audience);
        builder.UseSetting("Jwt:ExpiryMinutes", "60");
        builder.UseSetting("Seed:AdminEmail", AdminEmail);
        builder.UseSetting("Seed:AdminPassword", AdminPassword);
        // The tests run the email sender themselves; no background worker.
        builder.UseSetting("Email:WorkerEnabled", "false");
        builder.UseSetting("Reminders:WorkerEnabled", "false");
        // Tests sign in many times from one address; RateLimitTests checks the limit itself.
        // Test accounts use @test.local; UsersApiTests checks the @uom.lk rule.
        builder.UseSetting("Accounts:EmailDomain", "");
        builder.UseSetting("RateLimiting:LoginsPerMinute", "10000");

        builder.ConfigureServices(services =>
        {
            // Replace the PostgreSQL registration with SQLite.
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<ApplicationDbContext>>();
            // Keep the audit and timestamp/soft-delete interceptors, as Program.cs does, so team tables
            // (BaseEntity) get created_at/updated_at; SQLite has no now() default to fall back on.
            services.AddDbContext<ApplicationDbContext>((sp, options) =>
                options.UseSqlite(_connection)
                    .AddInterceptors(
                        sp.GetRequiredService<AuditInterceptor>(),
                        sp.GetRequiredService<TimestampSoftDeleteInterceptor>()));
        });
    }

    public async Task InitializeAsync()
    {
        // An in-memory SQLite database lives only while its connection is open.
        await _connection.OpenAsync();

        using (var scope = Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await db.Database.EnsureCreatedAsync();
        }

        await DbSeeder.SeedAsync(Services);
    }

    /// <summary>Creates an extra user, e.g. for tests that would lock the admin.</summary>
    public async Task CreateUserAsync(string email, string password, string role)
    {
        using var scope = Services.CreateScope();
        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "Test User",
        };

        var result = await userManager.CreateAsync(user, password);
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Description)));

        await userManager.AddToRoleAsync(user, role);
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await _connection.DisposeAsync();
        await base.DisposeAsync();
    }
}
