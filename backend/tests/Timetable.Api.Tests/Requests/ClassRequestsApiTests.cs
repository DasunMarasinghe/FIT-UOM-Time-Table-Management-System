using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Contracts.Auth;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Domain.Notifications;
using Timetable.Api.Tests.Infrastructure;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Tests.Requests;

/// <summary>Class requests and approvals against real PostgreSQL (clash constraints included).</summary>
public class ClassRequestsApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private const string Requests = "/api/v1/class-requests";
    private const string Password = "TestUser123";

    // ---------- helpers ----------

    private static async Task<HttpClient> LoginAsync(WebApplicationFactory<Program> app, string email, string password)
    {
        var client = app.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
        return client;
    }

    private async Task<(string Id, string Email)> NewUserAsync(string role, Guid? batchId = null)
    {
        var email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@test.local";
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = email, Email = email, FullName = $"Test {role}", BatchId = batchId };
        Assert.True((await users.CreateAsync(user, Password)).Succeeded);
        await users.AddToRoleAsync(user, role);
        return (user.Id, email);
    }

    /// <summary>A lecturer account linked to the scenario's main lecturer (Dr. Perera).</summary>
    private async Task<(string Id, HttpClient Client)> LecturerAsync(Scenario s)
    {
        var (id, email) = await NewUserAsync(Roles.Lecturer);
        await factory.WithDbAsync(db => db.Lecturers.Where(l => l.Id == s.LecturerA)
            .ExecuteUpdateAsync(l => l.SetProperty(x => x.UserId, id)));
        return (id, await LoginAsync(factory, email, Password));
    }

    private async Task<(string Id, HttpClient Client)> RepAsync(Guid batchId)
    {
        var (id, email) = await NewUserAsync(Roles.StudentRep, batchId);
        return (id, await LoginAsync(factory, email, Password));
    }

    /// <summary>Tuesday of teaching week 3, 08:15–10:15 (no holiday, no break).</summary>
    private static Dictionary<string, object?> Body(
        Scenario s, Guid hall, string type = "EXTRA", Guid? offeringId = null, DateOnly? date = null,
        string start = "08:15:00", string end = "10:15:00", Guid? replaces = null) => new()
        {
            ["type"] = type,
            ["offeringId"] = offeringId ?? s.It2101,
            ["hallId"] = hall,
            ["date"] = (date ?? s.FirstMonday.AddDays(15)).ToString("yyyy-MM-dd"),
            ["startTime"] = start,
            ["endTime"] = end,
            ["purpose"] = "Cover chapter 5 before the mid-semester test",
            ["replacesOccurrenceId"] = replaces,
        };

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<JsonElement> Ok(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        var body = await Json(response);
        Assert.True(response.StatusCode == status, $"{response.StatusCode}: {body}");
        return body;
    }

    private static async Task Problem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await Json(response);
        Assert.True(response.StatusCode == status, $"{response.StatusCode}: {body}");
        Assert.Equal(code, body.GetProperty("code").GetString());
    }

    private static string Status(JsonElement request) => request.GetProperty("status").GetString()!;

    // ---------- tests ----------

    [Fact]
    public async Task A_lecturer_requests_an_extra_class_and_the_coordinator_approval_books_it()
    {
        var s = await factory.CreateScenarioAsync();
        var (lecturerUser, lecturer) = await LecturerAsync(s);
        var coordinator = await factory.ClientAsync(PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);
        var hall = s.NextHall();

        var submitted = await Ok(await lecturer.PostAsJsonAsync(Requests, Body(s, hall)), HttpStatusCode.Created);
        var request = submitted.GetProperty("request");
        Assert.Equal("PENDING", Status(request));
        Assert.Equal(s.LecturerA, request.GetProperty("lecturerId").GetGuid());
        // The page decides who may withdraw a request by comparing this with the signed-in user's id.
        Assert.Equal(lecturerUser, request.GetProperty("requestedById").GetString());
        Assert.False(submitted.GetProperty("check").GetProperty("hasHardClashes").GetBoolean());
        var id = request.GetProperty("id").GetGuid();

        var approved = await Ok(await coordinator.PostAsJsonAsync($"{Requests}/{id}/approve", new { comment = "OK" }));
        var result = approved.GetProperty("request");
        Assert.Equal("APPROVED", Status(result));
        Assert.Single(result.GetProperty("approvals").EnumerateArray());
        var sessionId = result.GetProperty("sessionId").GetGuid();

        await factory.WithDbAsync(async db =>
        {
            var session = await db.Sessions.SingleAsync(x => x.Id == sessionId);
            Assert.Equal(SessionSource.Extra, session.Source);
            Assert.Equal(Recurrence.Once, session.Recurrence);
            var occurrence = await db.Occurrences.SingleAsync(o => o.SessionId == sessionId);
            Assert.Equal(s.FirstMonday.AddDays(15), occurrence.Date);
            Assert.Equal(hall, occurrence.HallId);

            Assert.True(await db.Notifications.AnyAsync(n =>
                n.UserId == lecturerUser && n.Type == NotificationType.RequestDecision && n.Title.Contains("approved")));
        });
    }

    [Fact]
    public async Task A_slot_taken_before_approval_needs_a_new_time_then_books()
    {
        var s = await factory.CreateScenarioAsync();
        var (_, lecturer) = await LecturerAsync(s);
        var coordinator = await factory.ClientAsync(PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);
        var hall = s.NextHall();
        var date = s.FirstMonday.AddDays(15);

        var id = (await Ok(await lecturer.PostAsJsonAsync(Requests, Body(s, hall)), HttpStatusCode.Created))
            .GetProperty("request").GetProperty("id").GetGuid();

        // Meanwhile the coordinator books the same hall at the same time for another batch.
        var taken = await coordinator.PostAsJsonAsync("/api/v1/sessions", new Dictionary<string, object?>
        {
            ["offeringId"] = s.Itm2101, ["lecturerId"] = s.LecturerC, ["hallId"] = hall,
            ["dayOfWeek"] = "TUESDAY", ["startTime"] = "08:15:00", ["endTime"] = "10:15:00",
            ["sessionType"] = "LECTURE", ["recurrence"] = "ONCE", ["onceDate"] = date.ToString("yyyy-MM-dd"),
        });
        await Ok(taken, HttpStatusCode.Created);

        var refused = await Ok(await coordinator.PostAsJsonAsync($"{Requests}/{id}/approve", new { }));
        Assert.Equal("NEEDS_NEW_TIME", Status(refused.GetProperty("request")));
        Assert.Equal("HALL_CLASH", refused.GetProperty("check").GetProperty("hardClashes")[0].GetProperty("code").GetString());

        var moved = await Ok(await lecturer.PutAsJsonAsync($"{Requests}/{id}/time", new Dictionary<string, object?>
        {
            ["hallId"] = s.NextHall(), ["date"] = date.ToString("yyyy-MM-dd"), ["startTime"] = "08:15:00", ["endTime"] = "10:15:00",
        }));
        Assert.Equal("PENDING", Status(moved.GetProperty("request")));

        var approved = await Ok(await coordinator.PostAsJsonAsync($"{Requests}/{id}/approve", new { }));
        var final = approved.GetProperty("request");
        Assert.Equal("APPROVED", Status(final));
        Assert.Equal(2, final.GetProperty("approvals").GetArrayLength()); // round 1 and round 2
    }

    [Fact]
    public async Task A_student_rep_requests_a_revision_class_for_their_own_batch_only()
    {
        var s = await factory.CreateScenarioAsync();
        var (_, rep) = await RepAsync(s.ItBatch2024);

        var ok = await Ok(await rep.PostAsJsonAsync(Requests, Body(s, s.NextHall(), type: "REVISION")), HttpStatusCode.Created);
        Assert.Equal(s.LecturerA, ok.GetProperty("request").GetProperty("lecturerId").GetGuid()); // the main lecturer

        await Problem(await rep.PostAsJsonAsync(Requests, Body(s, s.NextHall(), type: "REVISION", offeringId: s.Itm2101)),
            HttpStatusCode.Forbidden, "NOT_YOUR_BATCH");
        await Problem(await rep.PostAsJsonAsync(Requests, Body(s, s.NextHall(), type: "EXTRA")),
            HttpStatusCode.BadRequest, "REVISION_ONLY");
    }

    [Fact]
    public async Task Rejecting_needs_a_reason_and_ends_the_request()
    {
        var s = await factory.CreateScenarioAsync();
        var (lecturerUser, lecturer) = await LecturerAsync(s);
        var coordinator = await factory.ClientAsync(PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);
        var id = (await Ok(await lecturer.PostAsJsonAsync(Requests, Body(s, s.NextHall())), HttpStatusCode.Created))
            .GetProperty("request").GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.BadRequest, (await coordinator.PostAsJsonAsync($"{Requests}/{id}/reject", new { reason = "" })).StatusCode);

        var rejected = await Ok(await coordinator.PostAsJsonAsync($"{Requests}/{id}/reject", new { reason = "Exam week for this batch" }));
        Assert.Equal("REJECTED", Status(rejected));
        Assert.Equal("Exam week for this batch", rejected.GetProperty("decisionComment").GetString());

        await Problem(await coordinator.PostAsJsonAsync($"{Requests}/{id}/approve", new { }), HttpStatusCode.Conflict, "INVALID_STATUS");
        await factory.WithDbAsync(async db => Assert.True(await db.Notifications.AnyAsync(n =>
            n.UserId == lecturerUser && n.Title.Contains("rejected") && n.Body.Contains("Exam week"))));
    }

    [Fact]
    public async Task Two_approvals_are_needed_when_configured_and_one_person_cannot_give_both()
    {
        var s = await factory.CreateScenarioAsync();
        var (lecturerId, lecturerEmail) = await NewUserAsync(Roles.Lecturer);
        await factory.WithDbAsync(db => db.Lecturers.Where(l => l.Id == s.LecturerA)
            .ExecuteUpdateAsync(l => l.SetProperty(x => x.UserId, lecturerId)));

        await using var twoSteps = factory.WithWebHostBuilder(b => b.UseSetting("ClassRequests:RequiredApprovals", "2"));
        var lecturer = await LoginAsync(twoSteps, lecturerEmail, Password);
        var coordinator = await LoginAsync(twoSteps, PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);
        var admin = await LoginAsync(twoSteps, ApiFactory.AdminEmail, ApiFactory.AdminPassword);

        var id = (await Ok(await lecturer.PostAsJsonAsync(Requests, Body(s, s.NextHall())), HttpStatusCode.Created))
            .GetProperty("request").GetProperty("id").GetGuid();

        var first = await Ok(await coordinator.PostAsJsonAsync($"{Requests}/{id}/approve", new { }));
        Assert.Equal("PENDING", Status(first.GetProperty("request")));
        Assert.Equal(1, first.GetProperty("request").GetProperty("approvalsGiven").GetInt32());

        await Problem(await coordinator.PostAsJsonAsync($"{Requests}/{id}/approve", new { }), HttpStatusCode.Conflict, "ALREADY_DECIDED");

        var second = await Ok(await admin.PostAsJsonAsync($"{Requests}/{id}/approve", new { }));
        Assert.Equal("APPROVED", Status(second.GetProperty("request")));
    }

    [Fact]
    public async Task A_makeup_must_replace_a_cancelled_class_of_the_same_offering()
    {
        var s = await factory.CreateScenarioAsync();
        var (_, lecturer) = await LecturerAsync(s);
        var admin = await factory.ClientAsync();

        var weekly = await Ok(await admin.PostAsJsonAsync("/api/v1/sessions", new Dictionary<string, object?>
        {
            ["offeringId"] = s.It2101, ["lecturerId"] = s.LecturerA, ["hallId"] = s.NextHall(),
            ["dayOfWeek"] = "MONDAY", ["startTime"] = "08:15:00", ["endTime"] = "10:15:00",
            ["sessionType"] = "LECTURE", ["recurrence"] = "WEEKLY",
        }), HttpStatusCode.Created);
        var sessionId = weekly.GetProperty("session").GetProperty("id").GetGuid();

        Guid scheduled = Guid.Empty, cancelled = Guid.Empty;
        await factory.WithDbAsync(async db =>
        {
            var classes = await db.Occurrences.Where(o => o.SessionId == sessionId).OrderBy(o => o.Date).ToListAsync();
            scheduled = classes[0].Id;
            cancelled = classes[1].Id;
            classes[1].Status = OccurrenceStatus.Cancelled;
            await db.SaveChangesAsync();
        });

        await Problem(await lecturer.PostAsJsonAsync(Requests, Body(s, s.NextHall(), type: "MAKEUP", replaces: scheduled)),
            HttpStatusCode.BadRequest, "NOT_A_CANCELLED_CLASS");
        await Ok(await lecturer.PostAsJsonAsync(Requests, Body(s, s.NextHall(), type: "MAKEUP", replaces: cancelled)),
            HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await lecturer.PostAsJsonAsync(Requests, Body(s, s.NextHall(), type: "MAKEUP"))).StatusCode);
    }

    [Fact]
    public async Task A_holiday_is_not_a_teaching_day()
    {
        var s = await factory.CreateScenarioAsync();
        var (_, lecturer) = await LecturerAsync(s);

        // The scenario's second Monday is a holiday.
        await Problem(await lecturer.PostAsJsonAsync(Requests, Body(s, s.NextHall(), date: s.FirstMonday.AddDays(7))),
            HttpStatusCode.BadRequest, "NOT_A_TEACHING_DAY");
    }

    [Fact]
    public async Task Only_requesters_submit_and_others_cannot_see_or_cancel_a_request()
    {
        var s = await factory.CreateScenarioAsync();
        var (_, lecturer) = await LecturerAsync(s);
        var student = await factory.ClientAsync(PostgresApiFactory.StudentEmail, PostgresApiFactory.StudentPassword);
        var (_, otherRep) = await RepAsync(s.ItBatch2024);

        Assert.Equal(HttpStatusCode.Forbidden, (await student.PostAsJsonAsync(Requests, Body(s, s.NextHall()))).StatusCode);

        var id = (await Ok(await lecturer.PostAsJsonAsync(Requests, Body(s, s.NextHall())), HttpStatusCode.Created))
            .GetProperty("request").GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await otherRep.GetAsync($"{Requests}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherRep.PostAsync($"{Requests}/{id}/cancel", null)).StatusCode);
        Assert.Equal(0, (await Ok(await otherRep.GetAsync(Requests))).GetProperty("total").GetInt32());

        var cancelled = await Ok(await lecturer.PostAsync($"{Requests}/{id}/cancel", null));
        Assert.Equal("CANCELLED", Status(cancelled));
    }

    [Fact]
    public async Task A_student_rep_created_on_the_Users_page_can_request_a_revision_class()
    {
        var s = await factory.CreateScenarioAsync();
        var admin = await factory.ClientAsync();
        var email = $"rep-{Guid.NewGuid():N}@test.local";
        await Ok(await admin.PostAsJsonAsync("/api/v1/users", new
        {
            email, fullName = "Nimali Rep", password = Password, roles = new[] { Roles.StudentRep }, batchId = s.ItBatch2024,
        }), HttpStatusCode.Created);

        var rep = await LoginAsync(factory, email, Password);

        await Ok(await rep.PostAsJsonAsync(Requests, Body(s, s.NextHall(), type: "REVISION")), HttpStatusCode.Created);
    }

    [Fact]
    public async Task Someone_with_requests_cannot_be_deleted_only_deactivated()
    {
        var s = await factory.CreateScenarioAsync();
        var (repId, rep) = await RepAsync(s.ItBatch2024);
        await Ok(await rep.PostAsJsonAsync(Requests, Body(s, s.NextHall(), type: "REVISION")), HttpStatusCode.Created);
        var admin = await factory.ClientAsync();

        await Problem(await admin.DeleteAsync($"/api/v1/users/{repId}"), HttpStatusCode.Conflict, "IN_USE");
        await Ok(await admin.PutAsJsonAsync($"/api/v1/users/{repId}/active", new { active = false }));
    }

    [Fact]
    public async Task Editing_an_approved_class_keeps_its_type_until_it_is_made_weekly()
    {
        var s = await factory.CreateScenarioAsync();
        var (_, lecturer) = await LecturerAsync(s);
        var coordinator = await factory.ClientAsync(PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);
        var id = (await Ok(await lecturer.PostAsJsonAsync(Requests, Body(s, s.NextHall())), HttpStatusCode.Created))
            .GetProperty("request").GetProperty("id").GetGuid();
        var session = (await Ok(await coordinator.PostAsJsonAsync($"{Requests}/{id}/approve", new { })))
            .GetProperty("request").GetProperty("sessionId").GetGuid();
        Dictionary<string, object?> Edit(string recurrence) => new()
        {
            ["offeringId"] = s.It2101, ["lecturerId"] = s.LecturerA, ["hallId"] = s.NextHall(), ["dayOfWeek"] = "TUESDAY",
            ["startTime"] = "13:15:00", ["endTime"] = "15:15:00", ["sessionType"] = "LECTURE", ["recurrence"] = recurrence,
            ["onceDate"] = recurrence == "ONCE" ? s.FirstMonday.AddDays(15).ToString("yyyy-MM-dd") : null,
        };

        var once = await Ok(await coordinator.PutAsJsonAsync($"/api/v1/sessions/{session}", Edit("ONCE")));
        Assert.Equal("EXTRA", once.GetProperty("session").GetProperty("source").GetString());

        var weekly = await Ok(await coordinator.PutAsJsonAsync($"/api/v1/sessions/{session}", Edit("WEEKLY")));
        Assert.Equal("TIMETABLE", weekly.GetProperty("session").GetProperty("source").GetString());
    }

    [Fact]
    public async Task A_lecturer_who_is_also_a_coordinator_cannot_decide_their_own_request()
    {
        var s = await factory.CreateScenarioAsync();
        var (id, _) = await LecturerAsync(s);
        var (otherId, _) = await NewUserAsync(Roles.StudentRep, s.ItBatch2024);
        string email = "", otherEmail = "";
        await factory.WithDbAsync(async db =>
        {
            var coordinator = await db.Roles.SingleAsync(r => r.Name == Roles.Coordinator);
            db.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<string> { UserId = id, RoleId = coordinator.Id });
            await db.SaveChangesAsync();
            email = (await db.Users.SingleAsync(u => u.Id == id)).Email!;
            otherEmail = (await db.Users.SingleAsync(u => u.Id == otherId)).Email!;
        });
        var both = await LoginAsync(factory, email, Password);
        var rep = await LoginAsync(factory, otherEmail, Password);
        async Task<Guid> SubmitAsync(HttpClient client, string type) =>
            (await Ok(await client.PostAsJsonAsync(Requests, Body(s, s.NextHall(), type: type)), HttpStatusCode.Created))
            .GetProperty("request").GetProperty("id").GetGuid();
        var own = await SubmitAsync(both, "EXTRA");
        var others = await SubmitAsync(rep, "REVISION");

        await Problem(await both.PostAsJsonAsync($"{Requests}/{own}/approve", new { }), HttpStatusCode.Conflict, "OWN_REQUEST");
        await Problem(await both.PostAsJsonAsync($"{Requests}/{own}/reject", new { reason = "No" }), HttpStatusCode.Conflict, "OWN_REQUEST");
        await Ok(await both.PostAsJsonAsync($"{Requests}/{others}/reject", new { reason = "Another day" }));

        // As a coordinator they see every request, and with mine=true only their own.
        async Task<List<Guid>> IdsAsync(string query) =>
            (await Ok(await both.GetAsync($"{Requests}?pageSize=100{query}"))).GetProperty("items").EnumerateArray()
            .Select(r => r.GetProperty("id").GetGuid()).ToList();
        Assert.Contains(others, await IdsAsync(""));
        Assert.Equal([own], await IdsAsync("&mine=true"));

        var admin = await factory.ClientAsync();
        await Ok(await admin.PostAsJsonAsync($"{Requests}/{own}/approve", new { }));
    }

    [Fact]
    public async Task The_admins_are_told_when_the_only_coordinator_asks_for_a_class()
    {
        var s = await factory.CreateScenarioAsync();
        var (id, lecturer) = await LecturerAsync(s);
        var others = new List<string>();
        await factory.WithDbAsync(async db =>
        {
            var role = (await db.Roles.SingleAsync(r => r.Name == Roles.Coordinator)).Id;
            others = await db.UserRoles.Where(r => r.RoleId == role).Select(r => r.UserId).ToListAsync();
            await db.Users.Where(u => others.Contains(u.Id)).ExecuteUpdateAsync(u => u.SetProperty(x => x.DeactivatedAt, DateTimeOffset.UtcNow));
            db.UserRoles.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<string> { UserId = id, RoleId = role });
            await db.SaveChangesAsync();
        });
        try
        {
            var request = (await Ok(await lecturer.PostAsJsonAsync(Requests, Body(s, s.NextHall())), HttpStatusCode.Created))
                .GetProperty("request").GetProperty("id").GetGuid();

            await factory.WithDbAsync(async db =>
            {
                var admin = await db.Users.SingleAsync(u => u.Email == ApiFactory.AdminEmail);
                Assert.True(await db.Notifications.AnyAsync(n => n.UserId == admin.Id && n.Link == $"/requests/{request}"));
            });
        }
        finally
        {
            await factory.WithDbAsync(db => db.Users.Where(u => others.Contains(u.Id))
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.DeactivatedAt, (DateTimeOffset?)null)));
        }
    }
}
