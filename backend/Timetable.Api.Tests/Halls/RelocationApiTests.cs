using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Tests.Timetable;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Tests.Halls;

/// <summary>Maintenance impact and the relocation plan (Member 4). Needs PostgreSQL in Docker.</summary>
public class RelocationApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    /// <summary>A weekly Monday lecture, 08:15–10:15, for IN2101 / IT 2024 (100 students).</summary>
    private async Task<Guid> CreateSessionAsync(Scenario s, Guid hallId)
    {
        var admin = await factory.ClientAsync();
        var response = await admin.PostAsJsonAsync("/api/v1/sessions", new
        {
            offeringId = s.It2101, lecturerId = s.LecturerA, hallId, dayOfWeek = "MONDAY",
            startTime = "08:15:00", endTime = "10:15:00", sessionType = "LECTURE", recurrence = "WEEKLY",
        });
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == HttpStatusCode.Created, json.ToString());
        return json.GetProperty("session").GetProperty("id").GetGuid();
    }

    /// <summary>Closes the hall for the first <paramref name="days"/> days of the scenario.</summary>
    private async Task<JsonElement> CloseAsync(Scenario s, Guid hallId, int days)
    {
        var admin = await factory.ClientAsync();
        var response = await admin.PostAsJsonAsync("/api/v1/maintenance", new
        {
            hallId,
            startsAt = SriLankaTime.ToUtc(s.FirstMonday, new TimeOnly(7, 0)),
            endsAt = SriLankaTime.ToUtc(s.FirstMonday.AddDays(days - 1), new TimeOnly(19, 0)),
            reason = "Ceiling repair",
        });
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == HttpStatusCode.Created, json.ToString());
        return json;
    }

    private async Task<JsonElement> PlanAsync(JsonElement closure)
    {
        var coordinator = await factory.ClientAsync(
            PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);
        var response = await coordinator.GetAsync(
            $"/api/v1/maintenance/{closure.GetProperty("id").GetGuid()}/relocation-plan");
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == HttpStatusCode.OK, json.ToString());
        return json;
    }

    [Fact]
    public async Task Recording_a_closure_lists_the_classes_and_the_plan_gives_each_a_new_hall()
    {
        var s = await factory.CreateScenarioAsync();
        var hall = s.Halls[0];
        await CreateSessionAsync(s, hall);

        // Three Mondays, the second of which is a holiday.
        var closure = await CloseAsync(s, hall, days: 15);

        var affected = closure.GetProperty("affectedClasses").EnumerateArray().ToList();
        Assert.Equal(2, affected.Count);
        Assert.Equal(s.FirstMonday.ToString("yyyy-MM-dd"), affected[0].GetProperty("date").GetString());
        Assert.Equal("08:15:00", affected[0].GetProperty("startTime").GetString());

        var plan = await PlanAsync(closure);

        Assert.Equal(2, plan.GetProperty("affectedCount").GetInt32());
        Assert.Equal(2, plan.GetProperty("placedCount").GetInt32());
        Assert.All(plan.GetProperty("moves").EnumerateArray(), move =>
        {
            var newHall = move.GetProperty("newHall");
            Assert.NotEqual(hall, newHall.GetProperty("hallId").GetGuid());
            Assert.True(newHall.GetProperty("capacity").GetInt32() >= 100);
            Assert.Equal("LECTURE_HALL", newHall.GetProperty("hallType").GetString());
        });

        // Nothing was changed.
        await factory.WithDbAsync(async db =>
            Assert.True(await db.Occurrences.Where(o => o.Session.OfferingId == s.It2101)
                .AllAsync(o => o.HallId == hall && o.Status == OccurrenceStatus.Scheduled)));
    }

    [Fact]
    public async Task A_cancelled_class_is_not_affected()
    {
        var s = await factory.CreateScenarioAsync();
        var sessionId = await CreateSessionAsync(s, s.Halls[1]);
        await factory.WithDbAsync(async db =>
        {
            var first = await db.Occurrences.SingleAsync(o => o.SessionId == sessionId && o.Date == s.FirstMonday);
            first.Status = OccurrenceStatus.Cancelled;
            await db.SaveChangesAsync();
        });

        var closure = await CloseAsync(s, s.Halls[1], days: 1);

        Assert.Empty(closure.GetProperty("affectedClasses").EnumerateArray());
        Assert.Equal(0, (await PlanAsync(closure)).GetProperty("affectedCount").GetInt32());
    }

    [Fact]
    public async Task A_class_with_no_suitable_hall_is_reported_not_dropped()
    {
        var s = await factory.CreateScenarioAsync();
        await CreateSessionAsync(s, s.Halls[2]);
        await factory.WithDbAsync(async db =>
        {
            var offering = await db.Offerings.SingleAsync(o => o.Id == s.It2101);
            offering.ExpectedStudents = 900; // no hall is this big
            await db.SaveChangesAsync();
        });

        var plan = await PlanAsync(await CloseAsync(s, s.Halls[2], days: 1));

        Assert.Equal(1, plan.GetProperty("unplacedCount").GetInt32());
        var move = Assert.Single(plan.GetProperty("moves").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, move.GetProperty("newHall").ValueKind);
        Assert.StartsWith("No hall is free", move.GetProperty("note").GetString());
        Assert.Equal(900, move.GetProperty("class").GetProperty("seatsNeeded").GetInt32());
    }

    [Fact]
    public async Task Only_staff_who_manage_closures_see_the_plan()
    {
        var s = await factory.CreateScenarioAsync();
        var closure = await CloseAsync(s, s.Halls[3], days: 1);
        var url = $"/api/v1/maintenance/{closure.GetProperty("id").GetGuid()}/relocation-plan";

        var student = await factory.ClientAsync(
            PostgresApiFactory.StudentEmail, PostgresApiFactory.StudentPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(url)).StatusCode);

        var admin = await factory.ClientAsync();
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.GetAsync($"/api/v1/maintenance/{Guid.NewGuid()}/relocation-plan")).StatusCode);
    }
}
