using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Domain.Identity;
using Timetable.Domain.Timetable;
using Occurrence = Timetable.Api.Domain.Timetable.Occurrence;

namespace Timetable.Api.Tests.Timetable;

/// <summary>Free slots and the unallocated list against real PostgreSQL. Needs Docker Desktop.</summary>
public class PlanningApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private const string Sessions = "/api/v1/sessions";

    private static Dictionary<string, object?> Body(
        Scenario s, Guid? offering = null, Guid? lecturer = null, string day = "MONDAY",
        string start = "08:15:00", string end = "10:15:00", string type = "LECTURE", int? group = null) => new()
        {
            ["offeringId"] = offering ?? s.It2101,
            ["lecturerId"] = lecturer ?? s.LecturerA,
            ["hallId"] = s.NextHall(),
            ["dayOfWeek"] = day,
            ["startTime"] = start,
            ["endTime"] = end,
            ["sessionType"] = type,
            ["recurrence"] = "WEEKLY",
            ["isOnline"] = false,
            ["groupNumber"] = group,
        };

    private static string SlotsUrl(Scenario s, int minutes = 120, string extra = "", int limit = 50) =>
        $"/api/v1/free-slots?offeringId={s.It2101}&lecturerId={s.LecturerA}&minutes={minutes}&limit={limit}{extra}";

    private static async Task<JsonElement> Json(HttpResponseMessage r) =>
        await r.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<HttpResponseMessage> Created(Task<HttpResponseMessage> request)
    {
        var response = await request;
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return response;
    }

    [Fact]
    public async Task Free_slots_avoid_the_times_of_existing_classes()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();

        // The same lecturer teaches another batch on Mondays 08:15-10:15.
        await Created(client.PostAsJsonAsync(Sessions, Body(s, offering: s.Itm2101)));

        var response = await client.GetAsync(SlotsUrl(s));
        var slots = await Json(response);
        Assert.True(response.StatusCode == HttpStatusCode.OK, slots.ToString());

        Assert.NotEmpty(slots.EnumerateArray());
        Assert.DoesNotContain(slots.EnumerateArray(), x =>
            x.GetProperty("dayOfWeek").GetString() == "MONDAY" &&
            string.CompareOrdinal(x.GetProperty("startTime").GetString(), "08:15:00") >= 0 &&
            string.CompareOrdinal(x.GetProperty("startTime").GetString(), "10:15:00") < 0);

        Assert.InRange(slots[0].GetProperty("score").GetInt32(), 0, 100);
        Assert.True(slots[0].GetProperty("dateCount").GetInt32() >= 1);
    }

    [Fact]
    public async Task Every_free_slot_comes_with_a_hall_that_fits()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();

        var slots = await Json(await client.GetAsync(SlotsUrl(s)));

        Assert.NotEmpty(slots.EnumerateArray());
        Assert.All(slots.EnumerateArray(), x =>
        {
            Assert.NotEqual(Guid.Empty, x.GetProperty("hallId").GetGuid());
            Assert.False(string.IsNullOrEmpty(x.GetProperty("hallName").GetString()));
            Assert.True(x.GetProperty("spareSeats").GetInt32() >= 0);
        });

        var chosen = s.NextHall();
        var inChosen = await Json(await client.GetAsync(SlotsUrl(s, extra: $"&hallId={chosen}")));
        Assert.All(inChosen.EnumerateArray(), x =>
        {
            Assert.Equal(chosen, x.GetProperty("hallId").GetGuid());
            Assert.Equal(100, x.GetProperty("spareSeats").GetInt32()); // 200 seats, 100 students
            Assert.Equal(200, x.GetProperty("hallCapacity").GetInt32());
        });
    }

    [Fact]
    public async Task The_dashboard_counts_one_semesters_timetable()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        var url = $"/api/v1/dashboard/coordinator?semesterId={s.SemesterId}";

        var empty = await Json(await client.GetAsync(url));
        Assert.Equal(0, empty.GetProperty("sessions").GetInt32());
        Assert.Equal(3, empty.GetProperty("offeringsNotScheduled").GetInt32());
        Assert.Equal(0, empty.GetProperty("blockingProblems").GetInt32());

        var created = await Json(await Created(client.PostAsJsonAsync(Sessions, Body(s))));
        var sessionId = created.GetProperty("id").GetGuid();

        // The scenario's classes are years ahead, so add three dated today for the week counts.
        var today = DateOnly.FromDateTime(SriLankaTime.ToLocal(DateTimeOffset.UtcNow));
        await factory.WithDbAsync(async db =>
        {
            var template = await db.Occurrences.AsNoTracking().FirstAsync(o => o.SessionId == sessionId);
            Occurrence Today(int hour, OccurrenceStatus status) => new()
            {
                SessionId = sessionId, Date = today,
                StartsAt = SriLankaTime.ToUtc(today, new(hour, 0)), EndsAt = SriLankaTime.ToUtc(today, new(hour + 1, 0)),
                HallId = template.HallId, LecturerId = template.LecturerId, BatchId = template.BatchId, Status = status,
            };
            db.Occurrences.AddRange(
                Today(9, OccurrenceStatus.Scheduled), Today(14, OccurrenceStatus.Moved),
                Today(16, OccurrenceStatus.Cancelled));
            await db.SaveChangesAsync();
        });

        var after = await Json(await client.GetAsync(url));
        Assert.Equal(1, after.GetProperty("sessions").GetInt32());
        Assert.Equal(2, after.GetProperty("classesThisWeek").GetInt32());
        Assert.Equal(2, after.GetProperty("classesToday").GetInt32());
        Assert.Equal(1, after.GetProperty("cancelledThisWeek").GetInt32());
        Assert.Equal(1, after.GetProperty("movedThisWeek").GetInt32());
        Assert.Equal(2, after.GetProperty("offeringsNotScheduled").GetInt32());
        Assert.Equal(1, after.GetProperty("offeringsPartlyScheduled").GetInt32());
    }

    [Fact]
    public async Task The_dashboard_defaults_to_the_active_semester_and_is_for_editors()
    {
        var coordinator = await factory.ClientAsync(
            PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);
        var student = await factory.ClientAsync(
            PostgresApiFactory.StudentEmail, PostgresApiFactory.StudentPassword);

        var active = await Json(await coordinator.GetAsync("/api/v1/dashboard/coordinator"));
        Assert.Equal("ACTIVE", active.GetProperty("status").GetString());
        Assert.Equal("2026/2027", active.GetProperty("academicYear").GetString());

        var unknown = await coordinator.GetAsync($"/api/v1/dashboard/coordinator?semesterId={Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/api/v1/dashboard/coordinator")).StatusCode);
    }

    [Fact]
    public async Task A_slot_next_to_the_batchs_class_is_suggested_first()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        await Created(client.PostAsJsonAsync(Sessions, Body(s, offering: s.It2111, lecturer: s.LecturerB,
            day: "WEDNESDAY", start: "08:15:00", end: "09:15:00")));

        var slots = await Json(await client.GetAsync(SlotsUrl(s, minutes: 60)));

        var best = slots[0];
        Assert.Equal("WEDNESDAY", best.GetProperty("dayOfWeek").GetString());
        Assert.Equal("09:15:00", best.GetProperty("startTime").GetString());
        Assert.Contains("Right after IN2111", best.GetProperty("reasons").EnumerateArray().Select(r => r.GetString()));
    }

    [Fact]
    public async Task A_one_off_search_needs_dates_and_returns_single_dates()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();

        var missing = await client.GetAsync(SlotsUrl(s, extra: "&recurrence=ONCE"));
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);

        var from = s.FirstMonday.AddDays(14);
        var ok = await Json(await client.GetAsync(
            SlotsUrl(s, extra: $"&recurrence=ONCE&from={from:yyyy-MM-dd}&to={from.AddDays(4):yyyy-MM-dd}")));

        Assert.NotEmpty(ok.EnumerateArray());
        Assert.All(ok.EnumerateArray(), x => Assert.Equal(1, x.GetProperty("dateCount").GetInt32()));
    }

    [Fact]
    public async Task Free_slots_need_an_allocated_lecturer_and_a_real_hall()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();

        var unallocated = await client.GetAsync(
            $"/api/v1/free-slots?offeringId={s.It2101}&lecturerId={s.Unallocated}&minutes=120");
        Assert.Equal(HttpStatusCode.BadRequest, unallocated.StatusCode);
        Assert.Equal("LECTURER_NOT_ALLOCATED", (await Json(unallocated)).GetProperty("code").GetString());

        var unknownHall = await client.GetAsync(SlotsUrl(s, extra: $"&hallId={Guid.NewGuid()}"));
        Assert.Equal(HttpStatusCode.BadRequest, unknownHall.StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(SlotsUrl(s, extra: $"&hallId={s.NextHall()}"))).StatusCode);
    }

    [Theory]
    [InlineData(90, 10, "")]                    // a lecture must be 60 or 120 minutes
    [InlineData(120, 0, "")]                    // limit below 1
    [InlineData(120, 51, "")]                   // limit above 50
    [InlineData(120, 10, "&from=2040-01-01")]   // dates only for a ONCE search
    [InlineData(120, 10, "&recurrence=ONCE&from=2040-03-10&to=2040-03-01")]  // to before from
    public async Task Bad_free_slot_requests_are_refused(int minutes, int limit, string extra)
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();

        var response = await client.GetAsync(SlotsUrl(s, minutes, extra, limit));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION", (await Json(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task The_unallocated_list_shrinks_as_sessions_are_added()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        var url = $"/api/v1/offerings/unallocated?semesterId={s.SemesterId}";

        var before = await Json(await client.GetAsync(url));
        Assert.Equal(3, before.GetProperty("total").GetInt32());
        Assert.All(before.GetProperty("items").EnumerateArray(),
            o => Assert.Equal("NOT_SCHEDULED", o.GetProperty("status").GetString()));

        // IN2101 needs 4 hours a week: one 2-hour session leaves it partly scheduled.
        await Created(client.PostAsJsonAsync(Sessions, Body(s)));
        var partly = (await Json(await client.GetAsync(url))).GetProperty("items").EnumerateArray()
            .Single(o => o.GetProperty("offeringId").GetGuid() == s.It2101);
        Assert.Equal("PARTLY_SCHEDULED", partly.GetProperty("status").GetString());
        Assert.Equal(2m, partly.GetProperty("plannedHours").GetDecimal());
        Assert.Equal(2m, partly.GetProperty("missingHours").GetDecimal());

        // A second 2-hour session completes it, so it leaves the list.
        await Created(client.PostAsJsonAsync(Sessions, Body(s, day: "TUESDAY")));
        var after = await Json(await client.GetAsync(url));
        Assert.Equal(2, after.GetProperty("total").GetInt32());
        Assert.DoesNotContain(after.GetProperty("items").EnumerateArray(),
            o => o.GetProperty("offeringId").GetGuid() == s.It2101);
    }

    [Fact]
    public async Task Lab_groups_count_once_in_the_planned_hours()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();

        await Created(client.PostAsJsonAsync(Sessions, Body(s, type: "LAB", group: 1)));
        await Created(client.PostAsJsonAsync(Sessions, Body(s, lecturer: s.LecturerB, type: "LAB", group: 2)));

        var item = (await Json(await client.GetAsync($"/api/v1/offerings/unallocated?semesterId={s.SemesterId}")))
            .GetProperty("items").EnumerateArray().Single(o => o.GetProperty("offeringId").GetGuid() == s.It2101);

        Assert.Equal(2m, item.GetProperty("plannedHours").GetDecimal());
    }

    [Fact]
    public async Task Coordinators_can_plan_and_edit_but_students_cannot()
    {
        var s = await factory.CreateScenarioAsync();
        var coordinator = await factory.ClientAsync(
            PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);
        var student = await factory.ClientAsync(
            PostgresApiFactory.StudentEmail, PostgresApiFactory.StudentPassword);

        Assert.Equal(HttpStatusCode.OK, (await coordinator.GetAsync(SlotsUrl(s))).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await coordinator.GetAsync($"/api/v1/offerings/unallocated?semesterId={s.SemesterId}")).StatusCode);
        await Created(coordinator.PostAsJsonAsync(Sessions, Body(s)));

        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(SlotsUrl(s))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await student.GetAsync($"/api/v1/offerings/unallocated?semesterId={s.SemesterId}")).StatusCode);
    }

    // ---------- Screen 06: time window, equipment, and lecturers searching for themselves ----------

    [Fact]
    public async Task Free_slots_stay_inside_the_time_window()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();

        var response = await client.GetAsync(SlotsUrl(s, extra: "&earliestStart=10:00&latestEnd=15:00"));
        var slots = await Json(response);
        Assert.True(response.StatusCode == HttpStatusCode.OK, slots.ToString());

        Assert.NotEmpty(slots.EnumerateArray());
        Assert.All(slots.EnumerateArray(), x =>
        {
            Assert.True(string.CompareOrdinal(x.GetProperty("startTime").GetString(), "10:00:00") >= 0);
            Assert.True(string.CompareOrdinal(x.GetProperty("endTime").GetString(), "15:00:00") <= 0);
        });
    }

    [Fact]
    public async Task A_backwards_time_window_or_unknown_equipment_is_rejected()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();

        var backwards = await client.GetAsync(SlotsUrl(s, extra: "&earliestStart=15:00&latestEnd=10:00"));
        Assert.Equal(HttpStatusCode.BadRequest, backwards.StatusCode);

        var unknown = await client.GetAsync(SlotsUrl(s, extra: $"&equipment={Guid.NewGuid()}"));
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    [Fact]
    public async Task Free_slots_only_offer_halls_with_the_equipment_asked_for()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();

        // A new kind of equipment that only one hall has, in working order.
        var equipped = s.Halls[3];
        var equipment = new global::Timetable.Api.Domain.Halls.Equipment { Name = $"Smart board {Guid.NewGuid():N}" };
        await factory.WithDbAsync(async db =>
        {
            db.Add(equipment);
            db.Add(new global::Timetable.Api.Domain.Halls.HallEquipment { HallId = equipped, Equipment = equipment });
            await db.SaveChangesAsync();
        });

        var response = await client.GetAsync(SlotsUrl(s, extra: $"&equipment={equipment.Id}"));
        var slots = await Json(response);
        Assert.True(response.StatusCode == HttpStatusCode.OK, slots.ToString());

        Assert.NotEmpty(slots.EnumerateArray());
        Assert.All(slots.EnumerateArray(), x =>
        {
            Assert.Equal(equipped, x.GetProperty("hallId").GetGuid());
            // The results table lists the hall's working equipment by name.
            Assert.Contains(equipment.Name, x.GetProperty("hallEquipment").EnumerateArray().Select(e => e.GetString()));
        });

        // A chosen hall without it gives no slots at all.
        var other = s.Halls[4];
        var none = await Json(await client.GetAsync(SlotsUrl(s, extra: $"&equipment={equipment.Id}&hallId={other}")));
        Assert.Empty(none.EnumerateArray());
    }

    [Fact]
    public async Task A_lecturer_can_find_free_slots_for_themselves_but_not_for_a_colleague()
    {
        var s = await factory.CreateScenarioAsync();
        var email = $"lecturer-{Guid.NewGuid():N}@test.local";
        const string password = "TestLecturer123";

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = email, Email = email, FullName = "Test Lecturer" };
            Assert.True((await users.CreateAsync(user, password)).Succeeded);
            await users.AddToRoleAsync(user, Roles.Lecturer);
            await factory.WithDbAsync(db => db.Lecturers.Where(l => l.Id == s.LecturerA)
                .ExecuteUpdateAsync(l => l.SetProperty(x => x.UserId, user.Id)));
        }

        var lecturer = await factory.ClientAsync(email, password);

        var own = await lecturer.GetAsync(SlotsUrl(s));
        Assert.True(own.StatusCode == HttpStatusCode.OK, await own.Content.ReadAsStringAsync());

        var colleague = await lecturer.GetAsync(
            $"/api/v1/free-slots?offeringId={s.It2101}&lecturerId={s.LecturerB}&minutes=120");
        Assert.Equal(HttpStatusCode.Forbidden, colleague.StatusCode);
        Assert.Equal("NOT_YOUR_LECTURER", (await Json(colleague)).GetProperty("code").GetString());

        // Read only: lecturers still cannot change the timetable.
        Assert.Equal(HttpStatusCode.Forbidden, (await lecturer.PostAsJsonAsync(Sessions, Body(s))).StatusCode);
    }
}
