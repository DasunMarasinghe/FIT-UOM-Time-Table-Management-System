using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Tests.Halls;

/// <summary>The same database as the other PostgreSQL tests, with the sample hall manager account switched on.</summary>
public sealed class HallManagerSeedFactory : PostgresApiFactory
{
    public const string Email = "hallmanager@uom.example";
    public const string Password = "TestHallManager123";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Seed:HallManagerEmail", Email);
        builder.UseSetting("Seed:HallManagerPassword", Password);
    }
}

/// <summary>
/// The development hall manager (DbSeeder) manages the two sample buildings (HallsSeeder), so the
/// hall manager screens have halls to show. Needs Docker Desktop running.
/// </summary>
public class HallManagerSeedTests(HallManagerSeedFactory factory) : IClassFixture<HallManagerSeedFactory>
{
    private static readonly Guid LectureHall01 = SeedIds.For("hall:L1");
    private static readonly Guid MainBuilding = SeedIds.For("building:main");

    [Fact]
    public async Task The_sample_hall_manager_sees_and_changes_the_sample_halls()
    {
        var client = await factory.ClientAsync(HallManagerSeedFactory.Email, HallManagerSeedFactory.Password);

        var dashboard = await client.GetFromJsonAsync<JsonElement>("/api/v1/dashboard/hall");
        Assert.Equal(HallsSeeder.FacultyHalls.Count, dashboard.GetProperty("managedHalls").GetInt32());

        var changed = await client.PutAsJsonAsync($"/api/v1/halls/{LectureHall01}", new
        {
            name = "Lecture Hall 01", buildingId = MainBuilding, capacity = 125, hallType = "LECTURE_HALL",
        });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
    }

    [Fact]
    public async Task Another_hall_manager_cannot_change_the_sample_halls()
    {
        var email = $"hallmanager-{Guid.NewGuid():N}@test.local";
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = email, Email = email, FullName = "Other Hall Manager" };
            Assert.True((await users.CreateAsync(user, "TestUser123")).Succeeded);
            await users.AddToRoleAsync(user, Roles.HallManager);
        }

        var other = await factory.ClientAsync(email, "TestUser123");
        var response = await other.PutAsJsonAsync($"/api/v1/halls/{LectureHall01}", new
        {
            name = "Lecture Hall 01", buildingId = MainBuilding, capacity = 130, hallType = "LECTURE_HALL",
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("NOT_YOUR_HALL", (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        // They manage nothing, so they see no halls.
        var dashboard = await other.GetFromJsonAsync<JsonElement>("/api/v1/dashboard/hall");
        Assert.Equal(0, dashboard.GetProperty("managedHalls").GetInt32());
    }
}

/// <summary>Own database, because it changes who manages a sample building.</summary>
public class HallManagerSeedReassignTests(HallManagerSeedFactory factory) : IClassFixture<HallManagerSeedFactory>
{
    [Fact]
    public async Task A_building_that_was_given_to_someone_else_is_not_taken_back_when_the_seed_runs_again()
    {
        string otherId;
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var other = new ApplicationUser { UserName = "second-manager@test.local", Email = "second-manager@test.local", FullName = "Second" };
            Assert.True((await users.CreateAsync(other, "TestUser123")).Succeeded);
            otherId = other.Id;
        }

        await factory.WithDbAsync(async db =>
        {
            var main = await db.Buildings.SingleAsync(b => b.Id == SeedIds.For("building:main"));
            main.ManagerId = otherId;
            await db.SaveChangesAsync();
        });

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<HallsSeeder>().SeedAsync();
        }

        await factory.WithDbAsync(async db =>
        {
            var buildings = await db.Buildings.Where(b => b.Id == SeedIds.For("building:main") || b.Id == SeedIds.For("building:annex"))
                .ToDictionaryAsync(b => b.Id, b => b.ManagerId);
            Assert.Equal(otherId, buildings[SeedIds.For("building:main")]);
            Assert.NotNull(buildings[SeedIds.For("building:annex")]);
            Assert.NotEqual(otherId, buildings[SeedIds.For("building:annex")]);
        });
    }
}
