using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Tests.Infrastructure;
using Timetable.Domain.Timetable;
using OccurrenceRow = Timetable.Api.Domain.Timetable.Occurrence;

namespace Timetable.Api.Tests.Changes;

/// <summary>
/// Cancel, reschedule and relocate single classes against real PostgreSQL.
/// A weekly Monday class in the test scenario has 8 dates: weeks 1, 3, 4, 5, 7, 8, 9 and 10
/// (week 2 is a holiday Monday, week 6 a break).
/// </summary>
public class SessionChangesApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private const string Password = "TestUser123";

    // ---------- helpers ----------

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

    private async Task<(string Id, HttpClient Client)> LecturerAsync(Guid lecturerId)
    {
        var (id, client) = await UserAsync(Roles.Lecturer);
        await factory.WithDbAsync(db => db.Lecturers.Where(l => l.Id == lecturerId)
            .ExecuteUpdateAsync(l => l.SetProperty(x => x.UserId, id)));
        return (id, client);
    }

    private Task<HttpClient> CoordinatorAsync() =>
        factory.ClientAsync(PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);

    private static Dictionary<string, object?> Weekly(Scenario s, Guid hall, string start = "08:15:00", string end = "10:15:00") => new()
    {
        ["offeringId"] = s.It2101, ["lecturerId"] = s.LecturerA, ["hallId"] = hall,
        ["dayOfWeek"] = "MONDAY", ["startTime"] = start, ["endTime"] = end,
        ["sessionType"] = "LECTURE", ["recurrence"] = "WEEKLY",
    };

    /// <summary>Creates IN2101's Monday class and returns the session id and its dated classes in order.</summary>
    private async Task<(Guid SessionId, List<OccurrenceRow> Classes)> WeeklyClassAsync(Scenario s, Guid hall)
    {
        var created = await Ok(await (await CoordinatorAsync()).PostAsJsonAsync("/api/v1/sessions", Weekly(s, hall)),
            HttpStatusCode.Created);
        var sessionId = created.GetProperty("session").GetProperty("id").GetGuid();
        return (sessionId, await ClassesAsync(sessionId));
    }

    private async Task<List<OccurrenceRow>> ClassesAsync(Guid sessionId)
    {
        List<OccurrenceRow> classes = [];
        await factory.WithDbAsync(async db => classes = await db.Occurrences.AsNoTracking()
            .Where(o => o.SessionId == sessionId).OrderBy(o => o.StartsAt).ToListAsync());
        return classes;
    }

    private static Dictionary<string, object?> NewTime(
        DateOnly date, Guid? hall = null, string start = "10:30:00", string end = "12:30:00") => new()
        {
            ["date"] = date.ToString("yyyy-MM-dd"), ["startTime"] = start, ["endTime"] = end,
            ["hallId"] = hall, ["reason"] = "Lecturer attending a conference",
        };

    private static async Task<JsonElement> Ok(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == status, $"{response.StatusCode}: {body}");
        return body;
    }

    private static async Task<JsonElement> Problem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await Ok(response, status);
        Assert.Equal(code, body.GetProperty("code").GetString());
        return body;
    }

    private static string Cancel(Guid id) => $"/api/v1/occurrences/{id}/cancel";
    private static string Reschedule(Guid id) => $"/api/v1/occurrences/{id}/reschedule";
    private static string Relocate(Guid id) => $"/api/v1/occurrences/{id}/relocate";

    // ---------- tests ----------

    [Fact]
    public async Task A_lecturer_cancels_their_class_and_the_batch_and_coordinator_are_told()
    {
        var s = await factory.CreateScenarioAsync();
        var (lecturerUser, lecturer) = await LecturerAsync(s.LecturerA);
        var (student, studentClient) = await UserAsync(Roles.Student, s.ItBatch2024);
        var (_, classes) = await WeeklyClassAsync(s, s.NextHall());

        var result = await Ok(await lecturer.PostAsJsonAsync(Cancel(classes[0].Id), new { reason = "Medical leave" }));
        var change = result.GetProperty("change");
        Assert.Equal("CANCEL", change.GetProperty("type").GetString());
        Assert.Equal(s.FirstMonday.ToString("yyyy-MM-dd"), change.GetProperty("previousDate").GetString());
        Assert.Equal("08:15:00", change.GetProperty("previousStartTime").GetString());

        await factory.WithDbAsync(async db =>
        {
            Assert.Equal(OccurrenceStatus.Cancelled, (await db.Occurrences.SingleAsync(o => o.Id == classes[0].Id)).Status);
            Assert.True(await db.Notifications.AnyAsync(n => n.UserId == student && n.Body.Contains("Medical leave")));
            Assert.False(await db.Notifications.AnyAsync(n => n.UserId == lecturerUser && n.Body.Contains("Medical leave")));
            Assert.True(await db.Notifications.AnyAsync(n => n.Body.Contains("Medical leave")
                && db.Users.Any(u => u.Id == n.UserId && u.Email == PostgresApiFactory.CoordinatorEmail)));
        });

        // The student sees it in the history of their batch.
        var history = await Ok(await studentClient.GetAsync($"/api/v1/session-changes?occurrenceId={classes[0].Id}"));
        Assert.Equal(1, history.GetProperty("total").GetInt32());

        await Problem(await lecturer.PostAsJsonAsync(Cancel(classes[0].Id), new { reason = "Again" }),
            HttpStatusCode.Conflict, "INVALID_STATUS");
    }

    [Fact]
    public async Task A_lecturer_cannot_change_someone_elses_class_and_students_cannot_change_any()
    {
        var s = await factory.CreateScenarioAsync();
        var (_, other) = await LecturerAsync(s.LecturerB);
        var (_, student) = await UserAsync(Roles.Student, s.ItBatch2024);
        var (_, classes) = await WeeklyClassAsync(s, s.NextHall());

        await Problem(await other.PostAsJsonAsync(Cancel(classes[0].Id), new { reason = "x" }),
            HttpStatusCode.Forbidden, "NOT_YOUR_CLASS");
        Assert.Equal(HttpStatusCode.Forbidden,
            (await student.PostAsJsonAsync(Cancel(classes[0].Id), new { reason = "x" })).StatusCode);
        Assert.Equal(0, (await Ok(await other.GetAsync("/api/v1/session-changes"))).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Rescheduling_into_a_busy_hall_is_refused_with_other_times_then_a_free_slot_works()
    {
        var s = await factory.CreateScenarioAsync();
        var coordinator = await CoordinatorAsync();
        var hall = s.NextHall();
        var busyHall = s.NextHall();
        var wednesday = s.FirstMonday.AddDays(16); // week 3
        var (_, classes) = await WeeklyClassAsync(s, hall);

        // Another batch has the busy hall on Wednesday 10:30.
        await Ok(await coordinator.PostAsJsonAsync("/api/v1/sessions", new Dictionary<string, object?>
        {
            ["offeringId"] = s.Itm2101, ["lecturerId"] = s.LecturerC, ["hallId"] = busyHall,
            ["dayOfWeek"] = "WEDNESDAY", ["startTime"] = "10:30:00", ["endTime"] = "12:30:00",
            ["sessionType"] = "LECTURE", ["recurrence"] = "ONCE", ["onceDate"] = wednesday.ToString("yyyy-MM-dd"),
        }), HttpStatusCode.Created);

        var week3 = classes[1];
        var refused = await Problem(
            await coordinator.PostAsJsonAsync(Reschedule(week3.Id), NewTime(wednesday, busyHall)),
            HttpStatusCode.Conflict, "HALL_CLASH");
        Assert.NotEmpty(refused.GetProperty("suggestions").EnumerateArray());
        await factory.WithDbAsync(async db => Assert.Equal(OccurrenceStatus.Scheduled,
            (await db.Occurrences.SingleAsync(o => o.Id == week3.Id)).Status));

        var moved = await Ok(await coordinator.PostAsJsonAsync(Reschedule(week3.Id), NewTime(wednesday)));
        var change = moved.GetProperty("change");
        Assert.Equal("RESCHEDULE", change.GetProperty("type").GetString());
        Assert.Equal(wednesday.ToString("yyyy-MM-dd"), change.GetProperty("newDate").GetString());
        Assert.Equal(change.GetProperty("previousHallName").GetString(), change.GetProperty("newHallName").GetString());

        await factory.WithDbAsync(async db =>
        {
            var row = await db.Occurrences.SingleAsync(o => o.Id == week3.Id);
            Assert.Equal(OccurrenceStatus.Moved, row.Status);
            Assert.Equal(wednesday, row.Date);
            Assert.Equal(SriLankaTime.ToUtc(wednesday, new TimeOnly(10, 30)), row.StartsAt);
        });
    }

    [Fact]
    public async Task A_class_cannot_move_to_a_holiday_or_outside_teaching_rules()
    {
        var s = await factory.CreateScenarioAsync();
        var coordinator = await CoordinatorAsync();
        var (_, classes) = await WeeklyClassAsync(s, s.NextHall());
        var holiday = s.FirstMonday.AddDays(7);

        await Problem(await coordinator.PostAsJsonAsync(Reschedule(classes[1].Id), NewTime(holiday)),
            HttpStatusCode.BadRequest, "NOT_A_TEACHING_DAY");
        await Problem(
            await coordinator.PostAsJsonAsync(Reschedule(classes[1].Id),
                NewTime(s.FirstMonday.AddDays(16), start: "12:00:00", end: "13:00:00")), // lunch
            HttpStatusCode.BadRequest, "INVALID_TIME");
        await Problem(
            await coordinator.PostAsJsonAsync(Reschedule(classes[1].Id),
                NewTime(s.FirstMonday.AddDays(14), start: "08:15:00", end: "10:15:00")), // where it already is
            HttpStatusCode.BadRequest, "NO_CHANGE");
    }

    [Fact]
    public async Task Editing_the_weekly_session_does_not_bring_back_a_class_moved_to_another_week()
    {
        var s = await factory.CreateScenarioAsync();
        var coordinator = await CoordinatorAsync();
        var hall = s.NextHall();
        var (sessionId, classes) = await WeeklyClassAsync(s, hall);
        Assert.Equal(8, classes.Count);

        var originalDate = classes[1].Date;               // week 3 Monday
        var newDate = s.FirstMonday.AddDays(23);          // week 4 Wednesday
        await Ok(await coordinator.PostAsJsonAsync(Reschedule(classes[1].Id), NewTime(newDate)));

        await Ok(await coordinator.PutAsJsonAsync($"/api/v1/sessions/{sessionId}",
            Weekly(s, hall, start: "13:15:00", end: "15:15:00")));

        var after = await ClassesAsync(sessionId);
        Assert.Equal(8, after.Count);
        Assert.DoesNotContain(after, o => o.Date == originalDate);
        var moved = Assert.Single(after, o => o.Id == classes[1].Id);
        Assert.Equal(newDate, moved.Date);
        Assert.Equal(SriLankaTime.ToUtc(newDate, new TimeOnly(10, 30)), moved.StartsAt);
        // Every other class took the new weekly time.
        Assert.All(after.Where(o => o.Id != moved.Id),
            o => Assert.Equal(SriLankaTime.ToUtc(o.Date, new TimeOnly(13, 15)), o.StartsAt));
    }

    [Fact]
    public async Task A_hall_manager_moves_classes_only_out_of_halls_they_manage()
    {
        var s = await factory.CreateScenarioAsync();
        var (managerId, manager) = await UserAsync(Roles.HallManager);
        var (_, otherManager) = await UserAsync(Roles.HallManager);
        var hall = s.NextHall();
        var newHall = s.NextHall();
        var (_, classes) = await WeeklyClassAsync(s, hall);
        await factory.WithDbAsync(db => db.Buildings
            .Where(b => b.Halls.Any(h => h.Id == hall))
            .ExecuteUpdateAsync(b => b.SetProperty(x => x.ManagerId, managerId)));
        var body = new { hallId = newHall, reason = "Projector broken" };

        await Problem(await otherManager.PostAsJsonAsync(Relocate(classes[0].Id), body),
            HttpStatusCode.Forbidden, "NOT_YOUR_CLASS");

        var moved = await Ok(await manager.PostAsJsonAsync(Relocate(classes[0].Id), body));
        Assert.Equal("RELOCATE", moved.GetProperty("change").GetProperty("type").GetString());
        await factory.WithDbAsync(async db =>
            Assert.Equal(newHall, (await db.Occurrences.SingleAsync(o => o.Id == classes[0].Id)).HallId));
    }

    [Fact]
    public async Task A_cancelled_class_can_be_made_up_through_a_class_request()
    {
        var s = await factory.CreateScenarioAsync();
        var (_, lecturer) = await LecturerAsync(s.LecturerA);
        var (_, classes) = await WeeklyClassAsync(s, s.NextHall());
        await Ok(await lecturer.PostAsJsonAsync(Cancel(classes[0].Id), new { reason = "Sick" }));

        await Ok(await lecturer.PostAsJsonAsync("/api/v1/class-requests", new Dictionary<string, object?>
        {
            ["type"] = "MAKEUP", ["offeringId"] = s.It2101, ["hallId"] = s.NextHall(),
            ["date"] = s.FirstMonday.AddDays(15).ToString("yyyy-MM-dd"),
            ["startTime"] = "08:15:00", ["endTime"] = "10:15:00",
            ["purpose"] = "Makeup for the cancelled lecture", ["replacesOccurrenceId"] = classes[0].Id,
        }), HttpStatusCode.Created);
    }
}
