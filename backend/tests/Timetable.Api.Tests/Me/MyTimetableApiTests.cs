using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Contracts.Auth;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Tests.Infrastructure;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Tests.Me;

/// <summary>
/// "My timetable" and the personal dashboards against real PostgreSQL. A weekly Monday class in
/// the test scenario runs in weeks 1, 3, 4, 5, 7, 8, 9 and 10.
/// </summary>
public class MyTimetableApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private const string Password = "TestUser123";

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    // ---------- helpers ----------

    private async Task<(string Id, string Email, HttpClient Client)> UserAsync(string role, Guid? batchId = null)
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

        return (id, email, await factory.ClientAsync(email, Password));
    }

    private async Task<(string Id, string Email, HttpClient Client)> LecturerAsync(Guid lecturerId)
    {
        var user = await UserAsync(Roles.Lecturer);
        await factory.WithDbAsync(db => db.Lecturers.Where(l => l.Id == lecturerId)
            .ExecuteUpdateAsync(l => l.SetProperty(x => x.UserId, user.Id)));
        return user;
    }

    [Fact]
    public async Task A_lecturer_account_linked_by_the_admin_opens_its_dashboard()
    {
        var s = await factory.CreateScenarioAsync();
        var admin = await factory.ClientAsync();
        var email = $"linked-{Guid.NewGuid():N}@test.local";

        var created = await (await admin.PostAsJsonAsync("/api/v1/users", new
        {
            email, fullName = "Tharindu Silva", password = Password, roles = new[] { Roles.Lecturer },
        })).Content.ReadFromJsonAsync<JsonElement>();
        var lecturer = await factory.ClientAsync(email, Password);

        // Not linked yet: the dashboard explains why it is empty.
        var before = await lecturer.GetAsync("/api/v1/dashboard/lecturer");
        Assert.Equal(HttpStatusCode.Forbidden, before.StatusCode);
        Assert.Equal("NOT_A_LECTURER",
            (await before.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        (await admin.PutAsJsonAsync($"/api/v1/users/{created.GetProperty("id").GetString()}/lecturer",
            new { lecturerId = s.LecturerC })).EnsureSuccessStatusCode();

        var after = await lecturer.GetAsync("/api/v1/dashboard/lecturer");
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
    }

    private Task<HttpClient> CoordinatorAsync() =>
        factory.ClientAsync(PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);

    /// <summary>Only one semester can be ACTIVE, so the previous one is closed first.</summary>
    private Task PublishAsync(Scenario s) => factory.WithDbAsync(async db =>
    {
        await db.Semesters.Where(x => x.Status == SemesterStatus.Active)
            .ExecuteUpdateAsync(x => x.SetProperty(y => y.Status, SemesterStatus.Closed));
        await db.Semesters.Where(x => x.Id == s.SemesterId)
            .ExecuteUpdateAsync(x => x.SetProperty(y => y.Status, SemesterStatus.Active));
    });

    /// <summary>IN2101's Monday 08:15 class; returns the dated class ids in order.</summary>
    private async Task<List<Guid>> WeeklyClassAsync(Scenario s, Guid hall)
    {
        var response = await (await CoordinatorAsync()).PostAsJsonAsync("/api/v1/sessions", new Dictionary<string, object?>
        {
            ["offeringId"] = s.It2101, ["lecturerId"] = s.LecturerA, ["hallId"] = hall,
            ["dayOfWeek"] = "MONDAY", ["startTime"] = "08:15:00", ["endTime"] = "10:15:00",
            ["sessionType"] = "LECTURE", ["recurrence"] = "WEEKLY",
        });
        var created = await Ok(response, HttpStatusCode.Created);
        var sessionId = created.GetProperty("session").GetProperty("id").GetGuid();

        List<Guid> ids = [];
        await factory.WithDbAsync(async db => ids = await db.Occurrences
            .Where(o => o.SessionId == sessionId).OrderBy(o => o.StartsAt).Select(o => o.Id).ToListAsync());
        return ids;
    }

    private static async Task<JsonElement> Ok(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == status, $"{response.StatusCode}: {body}");
        return body;
    }

    private static async Task<JsonElement> WeekAsync(HttpClient client, DateOnly day) =>
        await Ok(await client.GetAsync($"/api/v1/me/timetable?week={day:yyyy-MM-dd}"));

    private static List<JsonElement> Classes(JsonElement timetable) =>
        timetable.GetProperty("days").EnumerateArray()
            .SelectMany(d => d.GetProperty("classes").EnumerateArray()).ToList();

    private static string Text(JsonElement element, string property) => element.GetProperty(property).GetString()!;

    // ---------- tests ----------

    [Fact]
    public async Task A_student_sees_their_batchs_week_with_the_cancelled_class_and_its_reason()
    {
        var s = await factory.CreateScenarioAsync();
        await PublishAsync(s);
        var ids = await WeeklyClassAsync(s, s.NextHall());
        var (_, _, student) = await UserAsync(Roles.Student, s.ItBatch2024);
        await Ok(await (await CoordinatorAsync()).PostAsJsonAsync($"/api/v1/occurrences/{ids[0]}/cancel",
            new { reason = "Lecturer unwell" }));

        var week = await WeekAsync(student, s.FirstMonday.AddDays(3)); // any day of the week works

        Assert.Equal("BATCH", Text(week, "view"));
        Assert.Equal(s.FirstMonday.ToString("yyyy-MM-dd"), Text(week, "weekStart"));
        Assert.Equal(5, week.GetProperty("days").GetArrayLength());
        var only = Assert.Single(Classes(week));
        Assert.Equal("IN2101", Text(only, "subjectCode"));
        Assert.Equal("08:15:00", Text(only, "startTime"));
        Assert.Equal("CANCELLED", Text(only, "status"));
        Assert.True(only.GetProperty("changedRecently").GetBoolean());
        Assert.Equal("Lecturer unwell", Text(only.GetProperty("change"), "reason"));

        // A student of another batch sees none of it, and an account with no batch has no view.
        var (_, _, other) = await UserAsync(Roles.Student, SeedIds.For("batch:ITM:2024"));
        Assert.Empty(Classes(await WeekAsync(other, s.FirstMonday)));
        var (_, _, unplaced) = await UserAsync(Roles.Student);
        Assert.Equal("NONE", Text(await WeekAsync(unplaced, s.FirstMonday), "view"));
    }

    [Fact]
    public async Task A_class_moved_to_another_week_shows_in_both_weeks()
    {
        var s = await factory.CreateScenarioAsync();
        await PublishAsync(s);
        var ids = await WeeklyClassAsync(s, s.NextHall());
        var (_, _, rep) = await UserAsync(Roles.StudentRep, s.ItBatch2024);
        var oldMonday = s.FirstMonday.AddDays(14);   // week 3
        var newDate = s.FirstMonday.AddDays(23);     // week 4 Wednesday
        await Ok(await (await CoordinatorAsync()).PostAsJsonAsync($"/api/v1/occurrences/{ids[1]}/reschedule",
            new Dictionary<string, object?>
            {
                ["date"] = newDate.ToString("yyyy-MM-dd"), ["startTime"] = "10:30:00", ["endTime"] = "12:30:00",
                ["reason"] = "Conference",
            }));

        var oldWeek = await WeekAsync(rep, oldMonday);
        Assert.Empty(Classes(oldWeek));
        var gone = Assert.Single(oldWeek.GetProperty("movedAway").EnumerateArray().ToList());
        Assert.Equal(newDate.ToString("yyyy-MM-dd"), Text(gone, "date"));
        Assert.Equal(oldMonday.ToString("yyyy-MM-dd"), Text(gone.GetProperty("change"), "previousDate"));

        var newWeek = await WeekAsync(rep, newDate);
        Assert.Equal(2, Classes(newWeek).Count); // week 4's own Monday class and the moved one
        var moved = Assert.Single(Classes(newWeek), c => Text(c, "status") == "MOVED");
        Assert.Equal("10:30:00", Text(moved, "startTime"));
        Assert.Equal("08:15:00", Text(moved.GetProperty("change"), "previousStartTime"));
        Assert.Empty(newWeek.GetProperty("movedAway").EnumerateArray());
    }

    [Fact]
    public async Task Lecturers_see_their_own_classes_and_hall_managers_their_halls()
    {
        var s = await factory.CreateScenarioAsync();
        await PublishAsync(s);
        var hall = s.NextHall();
        var ids = await WeeklyClassAsync(s, hall);
        var (_, _, lecturer) = await LecturerAsync(s.LecturerA);
        var (_, _, colleague) = await LecturerAsync(s.LecturerB);
        var (managerId, _, manager) = await UserAsync(Roles.HallManager);

        // The manager runs a building of their own that holds only this hall.
        var otherHall = s.NextHall();
        await factory.WithDbAsync(async db =>
        {
            var building = new Building { Name = $"Managed {Guid.NewGuid():N}", ManagerId = managerId };
            db.Buildings.Add(building);
            (await db.Halls.SingleAsync(h => h.Id == hall)).Building = building;
            await db.SaveChangesAsync();
        });

        var mine = await WeekAsync(lecturer, s.FirstMonday);
        Assert.Equal("LECTURER", Text(mine, "view"));
        Assert.Single(Classes(mine));
        Assert.Empty(Classes(await WeekAsync(colleague, s.FirstMonday)));

        var halls = await WeekAsync(manager, s.FirstMonday);
        Assert.Equal("HALLS", Text(halls, "view"));
        Assert.Single(Classes(halls));

        await Ok(await manager.PostAsJsonAsync($"/api/v1/occurrences/{ids[0]}/relocate",
            new { hallId = otherHall, reason = "Roof repairs" }));

        var after = await WeekAsync(manager, s.FirstMonday);
        Assert.Empty(Classes(after));
        var left = Assert.Single(after.GetProperty("movedAway").EnumerateArray().ToList());
        Assert.Equal("RELOCATE", Text(left.GetProperty("change"), "type"));
        // The lecturer still has the class, in the new hall.
        Assert.Single(Classes(await WeekAsync(lecturer, s.FirstMonday)));
    }

    [Fact]
    public async Task A_draft_semester_is_not_published()
    {
        var s = await factory.CreateScenarioAsync(); // stays DRAFT
        await WeeklyClassAsync(s, s.NextHall());
        var (_, _, student) = await UserAsync(Roles.Student, s.ItBatch2024);

        Assert.Empty(Classes(await WeekAsync(student, s.FirstMonday)));
    }

    [Fact]
    public async Task Dashboards_show_todays_classes_the_next_one_changes_and_requests()
    {
        var s = await factory.CreateScenarioAsync();
        await PublishAsync(s);
        var ids = await WeeklyClassAsync(s, s.NextHall());
        var (_, lecturerEmail, lecturer) = await LecturerAsync(s.LecturerA);
        var (_, studentEmail, student) = await UserAsync(Roles.Student, s.ItBatch2024);
        await Ok(await (await CoordinatorAsync()).PostAsJsonAsync($"/api/v1/occurrences/{ids[1]}/cancel",
            new { reason = "Strike" }));
        await Ok(await lecturer.PostAsJsonAsync("/api/v1/class-requests", new Dictionary<string, object?>
        {
            ["type"] = "EXTRA", ["offeringId"] = s.It2101, ["hallId"] = s.NextHall(),
            ["date"] = s.FirstMonday.AddDays(22).ToString("yyyy-MM-dd"), // week 4 Tuesday
            ["startTime"] = "08:15:00", ["endTime"] = "10:15:00", ["purpose"] = "Revision",
        }), HttpStatusCode.Created);

        // "Now" is Monday of week 3, 07:00: the day of the cancelled class.
        var monday = s.FirstMonday.AddDays(14);
        await using var app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(new FixedClock(SriLankaTime.ToUtc(monday, new TimeOnly(7, 0))))));

        async Task<HttpClient> SignInAsync(string email)
        {
            var client = app.CreateClient();
            var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
            var auth = await login.Content.ReadFromJsonAsync<AuthResponse>();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
            return client;
        }

        var teaching = await Ok(await (await SignInAsync(lecturerEmail)).GetAsync("/api/v1/dashboard/lecturer"));
        Assert.Equal(monday.ToString("yyyy-MM-dd"), Text(teaching, "today"));
        Assert.Equal("CANCELLED", Text(Assert.Single(teaching.GetProperty("todayClasses").EnumerateArray().ToList()), "status"));
        Assert.Equal(0, teaching.GetProperty("classesThisWeek").GetInt32());
        Assert.Equal(s.FirstMonday.AddDays(21).ToString("yyyy-MM-dd"), Text(teaching.GetProperty("nextClass"), "date"));
        Assert.Single(teaching.GetProperty("changesThisWeek").EnumerateArray());
        Assert.Equal(1, teaching.GetProperty("pendingRequests").GetInt32());

        var learning = await Ok(await (await SignInAsync(studentEmail)).GetAsync("/api/v1/dashboard/student"));
        Assert.Single(learning.GetProperty("changesThisWeek").EnumerateArray());
        Assert.Equal(0, learning.GetProperty("pendingRequests").GetInt32());
        Assert.True(learning.GetProperty("unreadNotifications").GetInt32() >= 1);

        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/api/v1/dashboard/lecturer")).StatusCode);
    }

    [Fact]
    public async Task A_lecturer_who_also_manages_halls_can_open_both_timetables()
    {
        var s = await factory.CreateScenarioAsync();
        var (id, _, client) = await LecturerAsync(s.LecturerB);
        var hall = s.NextHall();
        await WeeklyClassAsync(s, hall); // taught by lecturer A
        await PublishAsync(s);
        await factory.WithDbAsync(async db =>
        {
            var role = await db.Roles.SingleAsync(r => r.Name == Roles.HallManager);
            db.UserRoles.Add(new IdentityUserRole<string> { UserId = id, RoleId = role.Id });
            await db.SaveChangesAsync();
            await db.Buildings.Where(b => db.Halls.Any(h => h.Id == hall && h.BuildingId == b.Id))
                .ExecuteUpdateAsync(b => b.SetProperty(x => x.ManagerId, id));
        });
        var week = s.FirstMonday.AddDays(14).ToString("yyyy-MM-dd");

        var own = await Ok(await client.GetAsync($"/api/v1/me/timetable?week={week}"));
        var halls = await Ok(await client.GetAsync($"/api/v1/me/timetable?week={week}&halls=true"));

        Assert.Equal("LECTURER", Text(own, "view"));
        Assert.Empty(Classes(own));
        Assert.Equal("HALLS", Text(halls, "view"));
        Assert.NotEmpty(Classes(halls));
    }
}
