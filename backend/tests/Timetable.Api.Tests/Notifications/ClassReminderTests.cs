using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Domain.Notifications;
using Timetable.Api.Services.Notifications;
using Timetable.Api.Tests.Infrastructure;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Tests.Notifications;

/// <summary>"Class starts soon" notices against real PostgreSQL. The default lead time is 60 minutes.</summary>
public class ClassReminderTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private const string Password = "TestUser123";

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private async Task<string> UserAsync(string role, Guid? batchId = null)
    {
        var email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@test.local";
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = email, Email = email, FullName = $"Test {role}", BatchId = batchId };
        Assert.True((await users.CreateAsync(user, Password)).Succeeded);
        await users.AddToRoleAsync(user, role);
        return user.Id;
    }

    private Task<HttpClient> CoordinatorAsync() =>
        factory.ClientAsync(PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);

    /// <summary>IN2101's Monday 08:15 class (week 1 starts on the scenario's first Monday), published or left DRAFT.</summary>
    private async Task<(Scenario Scenario, List<Guid> Classes)> ClassAsync(bool publish = true)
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

    /// <summary>Runs the reminder job as if it were this time.</summary>
    private async Task<ReminderRun> RunAtAsync(DateOnly day, TimeOnly time)
    {
        await using var app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(new FixedClock(SriLankaTime.ToUtc(day, time)))));
        using var scope = app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ClassReminderService>().SendDueAsync(CancellationToken.None);
    }

    private async Task<List<string>> RemindersAsync(string userId)
    {
        List<string> titles = [];
        await factory.WithDbAsync(async db => titles = await db.Notifications
            .Where(n => n.UserId == userId && n.Type == NotificationType.ClassReminder)
            .OrderBy(n => n.Id).Select(n => n.Title).ToListAsync());
        return titles;
    }

    [Fact]
    public async Task A_class_starting_within_the_hour_reminds_its_lecturer_and_batch_once()
    {
        var (s, _) = await ClassAsync();
        var student = await UserAsync(Roles.Student, s.ItBatch2024);
        var optedOut = await UserAsync(Roles.Student, s.ItBatch2024);
        var otherBatch = await UserAsync(Roles.Student, SeedIds.For("batch:ITM:2024"));
        var lecturer = await UserAsync(Roles.Lecturer);
        await factory.WithDbAsync(async db =>
        {
            await db.Lecturers.Where(l => l.Id == s.LecturerA)
                .ExecuteUpdateAsync(l => l.SetProperty(x => x.UserId, lecturer));
            db.NotificationPreferences.Add(new NotificationPreference { UserId = optedOut, ClassReminders = false });
            await db.SaveChangesAsync();
        });

        // Two hours before: too early.
        Assert.Equal(0, (await RunAtAsync(s.FirstMonday, new TimeOnly(6, 0))).Classes);

        // 45 minutes before.
        var run = await RunAtAsync(s.FirstMonday, new TimeOnly(7, 30));
        Assert.Equal(1, run.Classes);
        Assert.Equal("IN2101 starts at 08:15", Assert.Single(await RemindersAsync(student)));
        Assert.Single(await RemindersAsync(lecturer));
        Assert.Empty(await RemindersAsync(optedOut));
        Assert.Empty(await RemindersAsync(otherBatch));

        // Running again, even later, sends nothing more.
        Assert.Equal(0, (await RunAtAsync(s.FirstMonday, new TimeOnly(7, 40))).Classes);
        Assert.Single(await RemindersAsync(student));

        // Once it has started there is nothing to remind.
        Assert.Equal(0, (await RunAtAsync(s.FirstMonday, new TimeOnly(8, 30))).Classes);
    }

    [Fact]
    public async Task A_class_that_moves_is_reminded_again_for_its_new_time()
    {
        var (s, classes) = await ClassAsync();
        var student = await UserAsync(Roles.Student, s.ItBatch2024);
        await RunAtAsync(s.FirstMonday, new TimeOnly(7, 30));
        Assert.Single(await RemindersAsync(student));

        (await (await CoordinatorAsync()).PostAsJsonAsync($"/api/v1/occurrences/{classes[0]}/reschedule",
            new Dictionary<string, object?>
            {
                ["date"] = s.FirstMonday.ToString("yyyy-MM-dd"), ["startTime"] = "14:00:00", ["endTime"] = "16:00:00",
                ["reason"] = "Clash with a seminar",
            })).EnsureSuccessStatusCode();

        Assert.Equal(1, (await RunAtAsync(s.FirstMonday, new TimeOnly(13, 30))).Classes);
        Assert.Equal(["IN2101 starts at 08:15", "IN2101 starts at 14:00"], await RemindersAsync(student));
    }

    [Fact]
    public async Task Cancelled_classes_and_draft_semesters_get_no_reminder()
    {
        var (s, classes) = await ClassAsync();
        (await (await CoordinatorAsync()).PostAsJsonAsync($"/api/v1/occurrences/{classes[0]}/cancel",
            new { reason = "Lecturer unwell" })).EnsureSuccessStatusCode();
        Assert.Equal(0, (await RunAtAsync(s.FirstMonday, new TimeOnly(7, 30))).Classes);

        var (draft, _) = await ClassAsync(publish: false);
        Assert.Equal(0, (await RunAtAsync(draft.FirstMonday, new TimeOnly(7, 30))).Classes);
    }
}
