using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Tests.Infrastructure;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Tests.Changes;

/// <summary>Applying a maintenance relocation plan against real PostgreSQL.</summary>
public class MaintenanceRelocationApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private const string Password = "TestUser123";

    private async Task<(string Id, HttpClient Client)> UserAsync(string role, Guid? batchId = null)
    {
        var email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@test.local";
        string id;
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = email, Email = email, FullName = $"Test {role}", BatchId = batchId };
            Assert.True((await users.CreateAsync(user, Password)).Succeeded);
            await users.AddToRoleAsync(user, role);
            id = user.Id;
        }

        return (id, await factory.ClientAsync(email, Password));
    }

    private Task<HttpClient> CoordinatorAsync() =>
        factory.ClientAsync(PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);

    private static async Task<JsonElement> Ok(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == status, $"{response.StatusCode}: {body}");
        return body;
    }

    [Fact]
    public async Task Classes_in_a_closed_hall_are_moved_recorded_and_announced_and_only_the_right_people_may()
    {
        var s = await factory.CreateScenarioAsync();
        var closedHall = s.NextHall();
        var coordinator = await CoordinatorAsync();
        var created = await Ok(await coordinator.PostAsJsonAsync("/api/v1/sessions", new Dictionary<string, object?>
        {
            ["offeringId"] = s.It2101, ["lecturerId"] = s.LecturerA, ["hallId"] = closedHall,
            ["dayOfWeek"] = "MONDAY", ["startTime"] = "08:15:00", ["endTime"] = "10:15:00",
            ["sessionType"] = "LECTURE", ["recurrence"] = "WEEKLY",
        }), HttpStatusCode.Created);
        var sessionId = created.GetProperty("session").GetProperty("id").GetGuid();

        var (studentId, _) = await UserAsync(Roles.Student, s.ItBatch2024);
        var (managerId, manager) = await UserAsync(Roles.HallManager);
        var (_, stranger) = await UserAsync(Roles.HallManager);

        Guid maintenanceId = Guid.Empty;
        List<Guid> classes = [];
        await factory.WithDbAsync(async db =>
        {
            // Closed from week 1 Monday to week 3 Friday: the week 1 and week 3 classes are hit.
            var closure = new HallMaintenance
            {
                HallId = closedHall, Reason = "Roof repairs",
                StartsAt = SriLankaTime.ToUtc(s.FirstMonday, new TimeOnly(0, 0)),
                EndsAt = SriLankaTime.ToUtc(s.FirstMonday.AddDays(18), new TimeOnly(0, 0)),
            };
            db.HallMaintenance.Add(closure);
            var building = await db.Halls.Where(h => h.Id == closedHall).Select(h => h.Building).SingleAsync();
            building.ManagerId = managerId;
            await db.SaveChangesAsync();
            maintenanceId = closure.Id;
            classes = await db.Occurrences.Where(o => o.SessionId == sessionId)
                .OrderBy(o => o.StartsAt).Select(o => o.Id).ToListAsync();
        });
        var url = $"/api/v1/maintenance/{maintenanceId}/relocate-classes";

        // Someone who does not manage the hall's building cannot move its classes.
        var refused = await stranger.PostAsJsonAsync(url, new { });
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await coordinator.PostAsJsonAsync($"/api/v1/maintenance/{Guid.NewGuid()}/relocate-classes", new { })).StatusCode);

        // The coordinator moves just the first class.
        var first = await Ok(await coordinator.PostAsJsonAsync(url, new { occurrenceIds = new[] { classes[0] } }));
        Assert.Equal(1, first.GetProperty("moved").GetInt32());
        var item = Assert.Single(first.GetProperty("classes").EnumerateArray().ToList());
        Assert.Equal("MOVED", item.GetProperty("result").GetString());
        Assert.NotEqual(JsonValueKind.Null, item.GetProperty("newHallName").ValueKind);

        await factory.WithDbAsync(async db =>
        {
            var moved = await db.Occurrences.SingleAsync(o => o.Id == classes[0]);
            Assert.NotEqual(closedHall, moved.HallId);
            Assert.Equal(OccurrenceStatus.Moved, moved.Status);
            Assert.Equal(closedHall, (await db.Occurrences.SingleAsync(o => o.Id == classes[1])).HallId);

            var change = await db.SessionChanges.SingleAsync(c => c.OccurrenceId == classes[0]);
            Assert.Equal(closedHall, change.PreviousHallId);
            Assert.Contains("Roof repairs", change.Reason);
            Assert.True(await db.Notifications.AnyAsync(n => n.UserId == studentId && n.Body.Contains("Roof repairs")));
        });

        // The building's manager moves the rest.
        var rest = await Ok(await manager.PostAsJsonAsync(url, new { }));
        Assert.Equal(1, rest.GetProperty("moved").GetInt32());
        Assert.Equal(0, rest.GetProperty("failed").GetInt32());
        await factory.WithDbAsync(async db =>
            Assert.DoesNotContain(closedHall, await db.Occurrences
                .Where(o => classes.Take(2).Contains(o.Id)).Select(o => o.HallId).ToListAsync())); // weeks 1 and 3; the later weeks are not closed

        // Nothing is left to move.
        Assert.Equal(0, (await Ok(await coordinator.PostAsJsonAsync(url, new { }))).GetProperty("classes").GetArrayLength());
    }
}
