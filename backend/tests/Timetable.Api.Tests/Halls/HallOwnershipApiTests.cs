using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Tests.Halls;

/// <summary>
/// A hall manager changes only the halls of buildings they manage (HallAccess). Administrators
/// change anything, and coordinators may record maintenance anywhere. Needs Docker Desktop running.
/// </summary>
public class HallOwnershipApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private const string Password = "TestUser123";

    // ---------- helpers ----------

    private static string Unique(string name) => $"{name} {Guid.NewGuid().ToString()[..8]}";

    private static async Task<JsonElement> Expect(HttpResponseMessage response, HttpStatusCode status)
    {
        var body = response.Content.Headers.ContentLength == 0 ? default : await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == status, $"Expected {status}, got {response.StatusCode}: {body}");
        return body;
    }

    /// <summary>Refused as 403 NOT_YOUR_HALL.</summary>
    private static async Task Refused(HttpResponseMessage response)
    {
        var body = await Expect(response, HttpStatusCode.Forbidden);
        Assert.Equal("NOT_YOUR_HALL", body.GetProperty("code").GetString());
    }

    private async Task<(HttpClient Client, string UserId)> ManagerAsync()
    {
        var email = $"hallmanager-{Guid.NewGuid():N}@test.local";
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = email, Email = email, FullName = "Test Hall Manager" };
        Assert.True((await users.CreateAsync(user, Password)).Succeeded);
        await users.AddToRoleAsync(user, Roles.HallManager);
        return (await factory.ClientAsync(email, Password), user.Id);
    }

    /// <summary>Two halls managers, each with a building and a hall, and an administrator.</summary>
    private sealed record World(
        HttpClient Admin,
        HttpClient ManagerA, string ManagerAId, Guid BuildingA, Guid HallA,
        HttpClient ManagerB, string ManagerBId, Guid BuildingB, Guid HallB,
        Guid EquipmentId);

    private async Task<Guid> AddAsync(HttpClient admin, string url, object body) =>
        (await Expect(await admin.PostAsJsonAsync(url, body), HttpStatusCode.Created)).GetProperty("id").GetGuid();

    private async Task<World> WorldAsync()
    {
        var admin = await factory.ClientAsync();
        var (a, aId) = await ManagerAsync();
        var (b, bId) = await ManagerAsync();

        var buildingA = await AddAsync(admin, "/api/v1/buildings", new { name = Unique("Building A"), managerId = aId });
        var buildingB = await AddAsync(admin, "/api/v1/buildings", new { name = Unique("Building B"), managerId = bId });
        var hallA = await AddAsync(admin, "/api/v1/halls", new { name = Unique("Hall A"), buildingId = buildingA, capacity = 100, hallType = "LECTURE_HALL" });
        var hallB = await AddAsync(admin, "/api/v1/halls", new { name = Unique("Hall B"), buildingId = buildingB, capacity = 100, hallType = "LECTURE_HALL" });
        var equipment = await AddAsync(admin, "/api/v1/equipment", new { name = Unique("Projector") });

        return new World(admin, a, aId, buildingA, hallA, b, bId, buildingB, hallB, equipment);
    }

    private static object HallBody(Guid buildingId, int capacity = 120) =>
        new { name = Unique("Hall"), buildingId, capacity, hallType = "LECTURE_HALL" };

    private static object Closure(Guid hallId, int startDay) => new
    {
        hallId,
        startsAt = new DateTimeOffset(2043, 3, startDay, 8, 0, 0, TimeSpan.FromHours(5.5)),
        endsAt = new DateTimeOffset(2043, 3, startDay + 1, 8, 0, 0, TimeSpan.FromHours(5.5)),
        reason = "Repairs",
    };

    // ---------- halls, equipment and opening hours ----------

    [Fact]
    public async Task A_hall_manager_changes_halls_of_their_own_building()
    {
        var w = await WorldAsync();

        await Expect(await w.ManagerA.PutAsJsonAsync($"/api/v1/halls/{w.HallA}", HallBody(w.BuildingA)), HttpStatusCode.OK);
        var added = await AddAsync(w.ManagerA, "/api/v1/halls", HallBody(w.BuildingA));

        var equipment = await Expect(await w.ManagerA.PostAsJsonAsync($"/api/v1/halls/{w.HallA}/equipment",
            new { equipmentId = w.EquipmentId, quantity = 2, condition = "WORKING" }), HttpStatusCode.Created);
        await Expect(await w.ManagerA.PutAsJsonAsync(
            $"/api/v1/halls/{w.HallA}/equipment/{equipment.GetProperty("id").GetGuid()}",
            new { equipmentId = w.EquipmentId, quantity = 3, condition = "WORKING" }), HttpStatusCode.OK);

        var window = await Expect(await w.ManagerA.PostAsJsonAsync($"/api/v1/halls/{w.HallA}/availability",
            new { dayOfWeek = "MONDAY", startTime = "08:00:00", endTime = "18:00:00" }), HttpStatusCode.Created);
        await Expect(await w.ManagerA.DeleteAsync(
            $"/api/v1/halls/{w.HallA}/availability/{window.GetProperty("id").GetGuid()}"), HttpStatusCode.NoContent);

        await Expect(await w.ManagerA.DeleteAsync($"/api/v1/halls/{added}"), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task A_hall_manager_cannot_change_a_hall_of_another_building()
    {
        var w = await WorldAsync();
        var anyId = Guid.NewGuid();

        await Refused(await w.ManagerA.PutAsJsonAsync($"/api/v1/halls/{w.HallB}", HallBody(w.BuildingB)));
        await Refused(await w.ManagerA.DeleteAsync($"/api/v1/halls/{w.HallB}"));
        await Refused(await w.ManagerA.PostAsJsonAsync($"/api/v1/halls/{w.HallB}/equipment",
            new { equipmentId = w.EquipmentId, quantity = 1, condition = "WORKING" }));
        await Refused(await w.ManagerA.PutAsJsonAsync($"/api/v1/halls/{w.HallB}/equipment/{anyId}",
            new { equipmentId = w.EquipmentId, quantity = 1, condition = "WORKING" }));
        await Refused(await w.ManagerA.DeleteAsync($"/api/v1/halls/{w.HallB}/equipment/{anyId}"));
        await Refused(await w.ManagerA.PostAsJsonAsync($"/api/v1/halls/{w.HallB}/availability",
            new { dayOfWeek = "MONDAY", startTime = "08:00:00", endTime = "18:00:00" }));
        await Refused(await w.ManagerA.PutAsJsonAsync($"/api/v1/halls/{w.HallB}/availability/{anyId}",
            new { dayOfWeek = "MONDAY", startTime = "08:00:00", endTime = "18:00:00" }));
        await Refused(await w.ManagerA.DeleteAsync($"/api/v1/halls/{w.HallB}/availability/{anyId}"));

        // Nor can they add a hall to it, or move one of theirs into it.
        await Refused(await w.ManagerA.PostAsJsonAsync("/api/v1/halls", HallBody(w.BuildingB)));
        await Refused(await w.ManagerA.PutAsJsonAsync($"/api/v1/halls/{w.HallA}", HallBody(w.BuildingB)));

        // Everyone signed in can still look.
        await Expect(await w.ManagerA.GetAsync($"/api/v1/halls/{w.HallB}"), HttpStatusCode.OK);
        await Expect(await w.ManagerA.GetAsync($"/api/v1/halls/{w.HallB}/equipment"), HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_administrator_changes_any_hall()
    {
        var w = await WorldAsync();

        await Expect(await w.Admin.PutAsJsonAsync($"/api/v1/halls/{w.HallB}", HallBody(w.BuildingB)), HttpStatusCode.OK);
        await Expect(await w.Admin.PostAsJsonAsync($"/api/v1/halls/{w.HallA}/availability",
            new { dayOfWeek = "FRIDAY", startTime = "08:00:00", endTime = "12:00:00" }), HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_missing_hall_is_still_not_found()
    {
        var w = await WorldAsync();

        await Expect(await w.ManagerA.PutAsJsonAsync($"/api/v1/halls/{Guid.NewGuid()}", HallBody(w.BuildingA)),
            HttpStatusCode.NotFound);
    }

    // ---------- maintenance ----------

    [Fact]
    public async Task A_hall_manager_records_maintenance_only_for_their_own_halls()
    {
        var w = await WorldAsync();

        var own = await Expect(await w.ManagerA.PostAsJsonAsync("/api/v1/maintenance", Closure(w.HallA, 1)), HttpStatusCode.Created);
        await Refused(await w.ManagerA.PostAsJsonAsync("/api/v1/maintenance", Closure(w.HallB, 1)));

        // Someone else's record cannot be changed or deleted, and mine cannot be moved to their hall.
        var theirs = await AddAsync(w.Admin, "/api/v1/maintenance", Closure(w.HallB, 5));
        await Refused(await w.ManagerA.PutAsJsonAsync($"/api/v1/maintenance/{theirs}", Closure(w.HallB, 5)));
        await Refused(await w.ManagerA.DeleteAsync($"/api/v1/maintenance/{theirs}"));
        await Refused(await w.ManagerA.PutAsJsonAsync(
            $"/api/v1/maintenance/{own.GetProperty("id").GetGuid()}", Closure(w.HallB, 9)));

        await Expect(await w.ManagerA.PutAsJsonAsync(
            $"/api/v1/maintenance/{own.GetProperty("id").GetGuid()}", Closure(w.HallA, 3)), HttpStatusCode.OK);
        await Expect(await w.ManagerA.DeleteAsync($"/api/v1/maintenance/{own.GetProperty("id").GetGuid()}"),
            HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Coordinators_record_maintenance_for_any_hall_but_do_not_change_halls()
    {
        var w = await WorldAsync();
        var coordinator = await factory.ClientAsync(
            PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);

        await Expect(await coordinator.PostAsJsonAsync("/api/v1/maintenance", Closure(w.HallB, 1)), HttpStatusCode.Created);

        var response = await coordinator.PutAsJsonAsync($"/api/v1/halls/{w.HallB}", HallBody(w.BuildingB));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode); // by role, as before
    }

    // ---------- buildings ----------

    [Fact]
    public async Task A_hall_manager_adds_a_building_only_as_its_manager_and_changes_only_their_own()
    {
        var w = await WorldAsync();

        await Refused(await w.ManagerA.PostAsJsonAsync("/api/v1/buildings", new { name = Unique("No manager") }));
        await Refused(await w.ManagerA.PostAsJsonAsync("/api/v1/buildings", new { name = Unique("Theirs"), managerId = w.ManagerBId }));
        await Expect(await w.ManagerA.PostAsJsonAsync("/api/v1/buildings",
            new { name = Unique("Mine"), managerId = w.ManagerAId }), HttpStatusCode.Created);

        await Expect(await w.ManagerA.PutAsJsonAsync($"/api/v1/buildings/{w.BuildingA}",
            new { name = Unique("Renamed"), managerId = w.ManagerAId }), HttpStatusCode.OK);
        await Refused(await w.ManagerA.PutAsJsonAsync($"/api/v1/buildings/{w.BuildingB}",
            new { name = Unique("Taken over"), managerId = w.ManagerAId }));
        await Refused(await w.ManagerA.DeleteAsync($"/api/v1/buildings/{w.BuildingB}"));

        await Expect(await w.Admin.PutAsJsonAsync($"/api/v1/buildings/{w.BuildingB}",
            new { name = Unique("Admin"), managerId = w.ManagerBId }), HttpStatusCode.OK);
    }
}
