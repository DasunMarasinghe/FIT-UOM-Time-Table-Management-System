using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Data;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Tests.Halls;

/// <summary>Halls, maintenance, allocations and availability (Member 4). Needs Docker Desktop running.</summary>
public class HallsApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private const string Password = "TestUser123";

    // ---------- helpers ----------

    private static string Unique(string name) => $"{name} {Guid.NewGuid().ToString()[..8]}";

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<JsonElement> Expect(HttpResponseMessage response, HttpStatusCode status)
    {
        var body = response.Content.Headers.ContentLength == 0 ? default : await Json(response);
        Assert.True(response.StatusCode == status, $"Expected {status}, got {response.StatusCode}: {body}");
        return body;
    }

    private static async Task Problem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await Expect(response, status);
        Assert.Equal(code, body.GetProperty("code").GetString());
    }

    /// <summary>A signed-in client for a new user with the given role.</summary>
    private async Task<(HttpClient Client, string UserId)> UserAsync(string role)
    {
        var email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@test.local";
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = email, Email = email, FullName = $"Test {role}" };
            Assert.True((await users.CreateAsync(user, Password)).Succeeded);
            await users.AddToRoleAsync(user, role);
            return (await factory.ClientAsync(email, Password), user.Id);
        }
    }

    /// <param name="managerId">A hall manager who adds a building must be its manager.</param>
    private static async Task<Guid> CreateHallAsync(HttpClient client, int capacity = 100, string? managerId = null)
    {
        var building = await Expect(await client.PostAsJsonAsync("/api/v1/buildings",
            new { name = Unique("Building"), location = "Test site", managerId }), HttpStatusCode.Created);

        var hall = await Expect(await client.PostAsJsonAsync("/api/v1/halls", new
        {
            name = Unique("Hall"),
            buildingId = building.GetProperty("id").GetGuid(),
            capacity,
            hallType = "LECTURE_HALL",
        }), HttpStatusCode.Created);

        return hall.GetProperty("id").GetGuid();
    }

    // ---------- buildings, halls, equipment ----------

    [Fact]
    public async Task Admin_creates_a_building_a_hall_and_attaches_equipment()
    {
        var admin = await factory.ClientAsync();
        var hallId = await CreateHallAsync(admin, capacity: 120);

        var hall = await Expect(await admin.GetAsync($"/api/v1/halls/{hallId}"), HttpStatusCode.OK);
        Assert.Equal(120, hall.GetProperty("capacity").GetInt32());
        Assert.Equal("LECTURE_HALL", hall.GetProperty("hallType").GetString());

        var projector = await Expect(await admin.PostAsJsonAsync("/api/v1/equipment",
            new { name = Unique("Projector") }), HttpStatusCode.Created);

        await Expect(await admin.PostAsJsonAsync($"/api/v1/halls/{hallId}/equipment", new
        {
            equipmentId = projector.GetProperty("id").GetGuid(),
            quantity = 2,
            condition = "WORKING",
        }), HttpStatusCode.Created);

        var list = await Expect(await admin.GetAsync($"/api/v1/halls/{hallId}/equipment"), HttpStatusCode.OK);
        var item = Assert.Single(list.EnumerateArray());
        Assert.Equal(2, item.GetProperty("quantity").GetInt32());

        // The same equipment twice in one hall is a duplicate.
        await Problem(await admin.PostAsJsonAsync($"/api/v1/halls/{hallId}/equipment", new
        {
            equipmentId = projector.GetProperty("id").GetGuid(),
            quantity = 1,
        }), HttpStatusCode.Conflict, "DUPLICATE");
    }

    [Fact]
    public async Task Students_cannot_change_halls_but_hall_managers_can()
    {
        var (student, _) = await UserAsync(Roles.Student);
        var (manager, managerId) = await UserAsync(Roles.HallManager);

        var response = await student.PostAsJsonAsync("/api/v1/buildings", new { name = Unique("Building") });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        // A hall manager adds buildings and halls of their own (HallOwnershipApiTests covers others').
        await CreateHallAsync(manager, managerId: managerId);

        // Everyone signed in can read.
        await Expect(await student.GetAsync("/api/v1/halls"), HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_hall_in_use_cannot_be_deleted()
    {
        var admin = await factory.ClientAsync();
        var hallId = await CreateHallAsync(admin);

        await Expect(await admin.PostAsJsonAsync($"/api/v1/halls/{hallId}/availability", new
        {
            dayOfWeek = "MONDAY", startTime = "08:00:00", endTime = "18:00:00",
        }), HttpStatusCode.Created);

        await Problem(await admin.DeleteAsync($"/api/v1/halls/{hallId}"), HttpStatusCode.Conflict, "IN_USE");
    }

    [Fact]
    public async Task Invalid_hall_is_refused_with_validation_errors()
    {
        var admin = await factory.ClientAsync();

        await Problem(await admin.PostAsJsonAsync("/api/v1/halls", new
        {
            name = "", buildingId = Guid.NewGuid(), capacity = 0, hallType = "LECTURE_HALL",
        }), HttpStatusCode.BadRequest, "VALIDATION");
    }

    // ---------- opening hours ----------

    [Fact]
    public async Task Overlapping_opening_hours_are_refused_but_touching_ones_are_fine()
    {
        var admin = await factory.ClientAsync();
        var hallId = await CreateHallAsync(admin);
        var url = $"/api/v1/halls/{hallId}/availability";

        await Expect(await admin.PostAsJsonAsync(url,
            new { dayOfWeek = "TUESDAY", startTime = "08:00:00", endTime = "12:00:00" }), HttpStatusCode.Created);

        await Problem(await admin.PostAsJsonAsync(url,
                new { dayOfWeek = "TUESDAY", startTime = "11:00:00", endTime = "14:00:00" }),
            HttpStatusCode.Conflict, "OVERLAP");

        await Expect(await admin.PostAsJsonAsync(url,
            new { dayOfWeek = "TUESDAY", startTime = "12:00:00", endTime = "18:00:00" }), HttpStatusCode.Created);

        // A different day never overlaps.
        await Expect(await admin.PostAsJsonAsync(url,
            new { dayOfWeek = "WEDNESDAY", startTime = "09:00:00", endTime = "10:00:00" }), HttpStatusCode.Created);
    }

    // ---------- maintenance ----------

    [Fact]
    public async Task Overlapping_maintenance_for_one_hall_is_refused()
    {
        var admin = await factory.ClientAsync();
        var hallId = await CreateHallAsync(admin);
        var start = new DateTimeOffset(2041, 5, 4, 8, 0, 0, TimeSpan.FromHours(5.5));

        var first = await Expect(await admin.PostAsJsonAsync("/api/v1/maintenance", new
        {
            hallId, startsAt = start, endsAt = start.AddDays(2), reason = "Projector replacement",
        }), HttpStatusCode.Created);

        // Stored in UTC, and the person who recorded it is kept.
        Assert.Equal(start.UtcDateTime, first.GetProperty("startsAt").GetDateTimeOffset().UtcDateTime);
        Assert.False(string.IsNullOrEmpty(first.GetProperty("recordedBy").GetString()));

        await Problem(await admin.PostAsJsonAsync("/api/v1/maintenance", new
        {
            hallId, startsAt = start.AddDays(1), endsAt = start.AddDays(3), reason = "Painting",
        }), HttpStatusCode.Conflict, "OVERLAP");

        // Starting exactly when the first ends is fine.
        await Expect(await admin.PostAsJsonAsync("/api/v1/maintenance", new
        {
            hallId, startsAt = start.AddDays(2), endsAt = start.AddDays(3), reason = "Painting",
        }), HttpStatusCode.Created);

        var list = await Expect(await admin.GetAsync($"/api/v1/maintenance?hallId={hallId}"), HttpStatusCode.OK);
        Assert.Equal(2, list.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Maintenance_that_ends_before_it_starts_is_a_validation_error()
    {
        var admin = await factory.ClientAsync();
        var hallId = await CreateHallAsync(admin);
        var start = new DateTimeOffset(2041, 6, 1, 8, 0, 0, TimeSpan.Zero);

        await Problem(await admin.PostAsJsonAsync("/api/v1/maintenance", new
        {
            hallId, startsAt = start, endsAt = start.AddHours(-1), reason = "Backwards",
        }), HttpStatusCode.BadRequest, "VALIDATION");
    }

    // ---------- allocations ----------

    [Fact]
    public async Task Coordinator_allocates_a_lecturer_once_per_offering()
    {
        var s = await factory.CreateScenarioAsync(allocate: false);
        var (coordinator, _) = await UserAsync(Roles.Coordinator);
        var (student, _) = await UserAsync(Roles.Student);
        var body = new { offeringId = s.It2101, lecturerId = s.LecturerA, weeklyHours = 3, role = "MAIN" };

        var created = await Expect(await coordinator.PostAsJsonAsync("/api/v1/allocations", body), HttpStatusCode.Created);
        Assert.Equal("IN2101", created.GetProperty("subjectCode").GetString());
        Assert.Equal(s.SemesterId, created.GetProperty("semesterId").GetGuid());

        await Problem(await coordinator.PostAsJsonAsync("/api/v1/allocations", body), HttpStatusCode.Conflict, "DUPLICATE");

        var forbidden = await student.PostAsJsonAsync("/api/v1/allocations",
            new { offeringId = s.It2111, lecturerId = s.LecturerA, weeklyHours = 3 });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        var list = await Expect(await coordinator.GetAsync($"/api/v1/allocations?semesterId={s.SemesterId}"), HttpStatusCode.OK);
        Assert.Equal(1, list.GetProperty("total").GetInt32());

        // The offering cannot be deleted while it has an allocation.
        var admin = await factory.ClientAsync();
        await Problem(await admin.DeleteAsync($"/api/v1/offerings/{s.It2101}"), HttpStatusCode.Conflict, "IN_USE");
    }

    [Fact]
    public async Task An_allocation_cannot_be_removed_or_moved_while_its_lecturer_teaches_classes()
    {
        var s = await factory.CreateScenarioAsync();
        var (coordinator, _) = await UserAsync(Roles.Coordinator);

        async Task<Guid> AllocationIdAsync(Guid lecturerId)
        {
            var list = await Expect(await coordinator.GetAsync(
                $"/api/v1/allocations?offeringId={s.It2101}&lecturerId={lecturerId}"), HttpStatusCode.OK);
            return list.GetProperty("items")[0].GetProperty("id").GetGuid();
        }

        // Dr. Perera (allocated as MAIN) teaches a weekly IN2101 lecture.
        var created = await Expect(await coordinator.PostAsJsonAsync("/api/v1/sessions", new
        {
            offeringId = s.It2101, lecturerId = s.LecturerA, hallId = s.NextHall(),
            dayOfWeek = "MONDAY", startTime = "08:15:00", endTime = "10:15:00",
            sessionType = "LECTURE", recurrence = "WEEKLY", isOnline = false,
        }), HttpStatusCode.Created);
        var sessionId = created.GetProperty("session").GetProperty("id").GetGuid();
        var used = await AllocationIdAsync(s.LecturerA);

        var refused = await Expect(await coordinator.DeleteAsync($"/api/v1/allocations/{used}"), HttpStatusCode.Conflict);
        Assert.Equal("IN_USE", refused.GetProperty("code").GetString());
        Assert.Contains("IN2101", refused.GetProperty("detail").GetString());
        Assert.Contains("1 timetable session.", refused.GetProperty("detail").GetString());

        // Other lecturers would inherit classes they were never given: refused.
        await Problem(await coordinator.PutAsJsonAsync($"/api/v1/allocations/{used}",
                new { offeringId = s.It2101, lecturerId = s.Unallocated, weeklyHours = 2, role = "MAIN" }),
            HttpStatusCode.Conflict, "IN_USE");

        // Hours and role can still change.
        var updated = await Expect(await coordinator.PutAsJsonAsync($"/api/v1/allocations/{used}",
                new { offeringId = s.It2101, lecturerId = s.LecturerA, weeklyHours = 4, role = "ASSISTANT" }),
            HttpStatusCode.OK);
        Assert.Equal(4, updated.GetProperty("weeklyHours").GetInt32());

        // Dr. Wijesinghe teaches nothing here, so that allocation goes at once.
        await Expect(await coordinator.DeleteAsync($"/api/v1/allocations/{await AllocationIdAsync(s.LecturerB)}"),
            HttpStatusCode.NoContent);

        // Once the class is deleted, Dr. Perera's allocation can go too.
        await Expect(await coordinator.DeleteAsync($"/api/v1/sessions/{sessionId}"), HttpStatusCode.NoContent);
        await Expect(await coordinator.DeleteAsync($"/api/v1/allocations/{used}"), HttpStatusCode.NoContent);
    }

    // ---------- lecturer availability ----------

    [Fact]
    public async Task A_lecturer_replaces_only_their_own_availability()
    {
        var (lecturer, userId) = await UserAsync(Roles.Lecturer);
        var mine = Guid.NewGuid();
        var other = SeedIds.For("lecturer:Kasun Wijesinghe");

        await factory.WithDbAsync(async db =>
        {
            db.Lecturers.Add(new Lecturer
            {
                Id = mine, UserId = userId, FullName = Unique("Test Lecturer"), Title = "Dr.",
                DepartmentId = SeedIds.For("department:IT"), MaxWeeklyHours = 12,
            });
            await db.SaveChangesAsync();
        });

        var admin = await factory.ClientAsync();
        await Expect(await admin.PutAsJsonAsync($"/api/v1/lecturers/{other}/availability", new
        {
            windows = new[] { new { dayOfWeek = "FRIDAY", startTime = "08:00:00", endTime = "10:00:00", available = false } },
        }), HttpStatusCode.OK);

        await Expect(await lecturer.PutAsJsonAsync("/api/v1/me/availability", new
        {
            windows = new[]
            {
                new { dayOfWeek = "MONDAY", startTime = "08:00:00", endTime = "12:00:00", available = true, reason = (string?)null },
                new { dayOfWeek = "MONDAY", startTime = "13:00:00", endTime = "17:00:00", available = false, reason = (string?)"Meetings" },
            },
        }), HttpStatusCode.OK);

        // Saving again replaces the whole list.
        var saved = await Expect(await lecturer.PutAsJsonAsync("/api/v1/me/availability", new
        {
            windows = new[] { new { dayOfWeek = "TUESDAY", startTime = "09:00:00", endTime = "11:00:00", available = true } },
        }), HttpStatusCode.OK);
        var window = Assert.Single(saved.GetProperty("windows").EnumerateArray());
        Assert.Equal("TUESDAY", window.GetProperty("dayOfWeek").GetString());
        Assert.Equal(mine, saved.GetProperty("lecturerId").GetGuid());

        // The other lecturer's list is untouched.
        var theirs = await Expect(await admin.GetAsync($"/api/v1/lecturers/{other}/availability"), HttpStatusCode.OK);
        Assert.Single(theirs.GetProperty("windows").EnumerateArray());

        // Lecturers cannot use the coordinator endpoints.
        var forbidden = await lecturer.GetAsync($"/api/v1/lecturers/{other}/availability");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task Overlapping_availability_windows_are_a_validation_error()
    {
        var admin = await factory.ClientAsync();
        var lecturerId = SeedIds.For("lecturer:Tharindu Silva");

        await Problem(await admin.PutAsJsonAsync($"/api/v1/lecturers/{lecturerId}/availability", new
        {
            windows = new[]
            {
                new { dayOfWeek = "MONDAY", startTime = "08:00:00", endTime = "12:00:00", available = true },
                new { dayOfWeek = "MONDAY", startTime = "11:00:00", endTime = "13:00:00", available = false },
            },
        }), HttpStatusCode.BadRequest, "VALIDATION");
    }

    [Fact]
    public async Task A_lecturer_account_without_a_lecturer_record_gets_403()
    {
        var (lecturer, _) = await UserAsync(Roles.Lecturer);
        await Problem(await lecturer.GetAsync("/api/v1/me/availability"), HttpStatusCode.Forbidden, "NO_LECTURER_PROFILE");
    }
}
