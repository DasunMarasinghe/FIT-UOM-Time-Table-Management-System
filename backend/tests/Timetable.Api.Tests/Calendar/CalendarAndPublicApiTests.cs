using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Contracts.Auth;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Tests.Infrastructure;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Tests.Calendar;

/// <summary>The calendar subscription link and the public display, against real PostgreSQL.</summary>
public class CalendarAndPublicApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private const string Password = "TestUser123";

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private async Task<(string Id, string Email)> StudentAsync(Guid batchId)
    {
        var email = $"student-{Guid.NewGuid():N}@test.local";
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = email, Email = email, FullName = "Test Student", BatchId = batchId };
        Assert.True((await users.CreateAsync(user, Password)).Succeeded);
        await users.AddToRoleAsync(user, Roles.Student);
        return (user.Id, email);
    }

    private Task<HttpClient> CoordinatorAsync() =>
        factory.ClientAsync(PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);

    /// <summary>A published semester with IN2101 on Mondays 08:15; returns the dated class ids.</summary>
    private async Task<(Scenario Scenario, List<Guid> Classes)> PublishedClassAsync(bool publish = true)
    {
        var s = await factory.CreateScenarioAsync();
        if (publish)
        {
            await factory.WithDbAsync(async db =>
            {
                await db.Semesters.Where(x => x.Status == SemesterStatus.Active)
                    .ExecuteUpdateAsync(x => x.SetProperty(y => y.Status, SemesterStatus.Closed));
                await db.Semesters.Where(x => x.Id == s.SemesterId)
                    .ExecuteUpdateAsync(x => x.SetProperty(y => y.Status, SemesterStatus.Active));
            });
        }

        var response = await (await CoordinatorAsync()).PostAsJsonAsync("/api/v1/sessions", new Dictionary<string, object?>
        {
            ["offeringId"] = s.It2101, ["lecturerId"] = s.LecturerA, ["hallId"] = s.NextHall(),
            ["dayOfWeek"] = "MONDAY", ["startTime"] = "08:15:00", ["endTime"] = "10:15:00",
            ["sessionType"] = "LECTURE", ["recurrence"] = "WEEKLY",
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sessionId = (await response.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("session").GetProperty("id").GetGuid();

        List<Guid> ids = [];
        await factory.WithDbAsync(async db => ids = await db.Occurrences
            .Where(o => o.SessionId == sessionId).OrderBy(o => o.StartsAt).Select(o => o.Id).ToListAsync());
        return (s, ids);
    }

    /// <summary>The API with "now" set to the scenario's first Monday, so its classes are current.</summary>
    private WebApplicationFactory<Program> AppAt(DateOnly day) =>
        factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(new FixedClock(SriLankaTime.ToUtc(day, new TimeOnly(7, 0))))));

    private static async Task<HttpClient> SignInAsync(WebApplicationFactory<Program> app, string email)
    {
        var client = app.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        var auth = await login.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
        return client;
    }

    private static async Task<string> NewLinkAsync(HttpClient client)
    {
        var response = await client.PostAsync("/api/v1/me/calendar-feed", content: null);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("path").GetString()!;
    }

    [Fact]
    public async Task The_secret_link_serves_my_classes_without_signing_in_until_it_is_replaced_or_removed()
    {
        var (s, ids) = await PublishedClassAsync();
        var (userId, email) = await StudentAsync(s.ItBatch2024);
        await using var app = AppAt(s.FirstMonday);
        var student = await SignInAsync(app, email);
        var anonymous = app.CreateClient(); // what Google Calendar does

        var first = await NewLinkAsync(student);
        Assert.Matches("^/calendar/[A-Za-z0-9_-]{43}\\.ics$", first);
        await factory.WithDbAsync(async db => Assert.DoesNotContain(
            first[10..^4], (await db.CalendarFeeds.SingleAsync(f => f.UserId == userId)).TokenHash));

        var file = await anonymous.GetAsync(first);
        Assert.Equal("text/calendar", file.Content.Headers.ContentType!.MediaType);
        var text = await file.Content.ReadAsStringAsync();
        Assert.Contains($"UID:{ids[0]}@uom-fit-timetable", text);
        Assert.Contains("SUMMARY:IN2101 lecture", text);
        Assert.DoesNotContain("STATUS:CANCELLED", text);

        // A cancelled class keeps its id, so the calendar app updates it instead of adding one.
        (await (await CoordinatorAsync()).PostAsJsonAsync($"/api/v1/occurrences/{ids[0]}/cancel",
            new { reason = "Lecturer unwell" })).EnsureSuccessStatusCode();
        text = (await anonymous.GetStringAsync(first)).Replace("\r\n ", "");
        Assert.Contains("STATUS:CANCELLED", text);
        Assert.Contains("SUMMARY:CANCELLED: IN2101 lecture", text);
        Assert.Contains("Lecturer unwell", text);

        var status = await student.GetFromJsonAsync<JsonElement>("/api/v1/me/calendar-feed");
        Assert.True(status.GetProperty("active").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, status.GetProperty("lastAccessedAt").ValueKind);

        var second = await NewLinkAsync(student);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(first)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync(second)).StatusCode);

        // A locked account stops receiving the timetable.
        await factory.WithDbAsync(db => db.Users.Where(u => u.Id == userId)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.LockoutEnd, new DateTimeOffset(2200, 1, 1, 0, 0, 0, TimeSpan.Zero))));
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(second)).StatusCode);
        await factory.WithDbAsync(db => db.Users.Where(u => u.Id == userId)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.LockoutEnd, (DateTimeOffset?)null)));

        Assert.Equal(HttpStatusCode.NoContent, (await student.DeleteAsync("/api/v1/me/calendar-feed")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(second)).StatusCode);

        var download = await student.GetAsync("/api/v1/me/calendar.ics");
        Assert.Equal("my-timetable.ics", download.Content.Headers.ContentDisposition!.FileName!.Trim('"'));
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/me/calendar.ics")).StatusCode);
    }

    [Fact]
    public async Task The_public_display_needs_no_sign_in_and_names_no_people_or_reasons()
    {
        var (s, ids) = await PublishedClassAsync();
        (await (await CoordinatorAsync()).PostAsJsonAsync($"/api/v1/occurrences/{ids[0]}/cancel",
            new { reason = "Medical leave" })).EnsureSuccessStatusCode();
        var anonymous = factory.CreateClient();
        var url = $"/api/v1/public/timetable?date={s.FirstMonday:yyyy-MM-dd}&batchId={s.ItBatch2024}";

        var response = await anonymous.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        var only = Assert.Single(JsonDocument.Parse(body).RootElement.GetProperty("classes").EnumerateArray().ToList());
        Assert.Equal("IN2101", only.GetProperty("subjectCode").GetString());
        Assert.Equal("CANCELLED", only.GetProperty("status").GetString());
        Assert.DoesNotContain("Perera", body);
        Assert.DoesNotContain("Medical", body);
    }

    [Fact]
    public async Task A_draft_semester_is_not_on_the_public_display()
    {
        var (s, _) = await PublishedClassAsync(publish: false);

        var day = await factory.CreateClient().GetFromJsonAsync<JsonElement>(
            $"/api/v1/public/timetable?date={s.FirstMonday:yyyy-MM-dd}");

        Assert.Empty(day.GetProperty("classes").EnumerateArray());
    }
}
