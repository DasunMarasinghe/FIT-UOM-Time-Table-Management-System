using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Halls;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Tests.Timetable;

/// <summary>Timetable problems and their fixes against real PostgreSQL. Needs Docker Desktop.</summary>
public class ProblemsApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private const string Sessions = "/api/v1/sessions";

    private static Dictionary<string, object?> Body(
        Scenario s, Guid? hall = null, Guid? lecturer = null, string day = "MONDAY",
        string start = "08:15:00", string end = "10:15:00", Guid? offering = null) => new()
        {
            ["offeringId"] = offering ?? s.It2101,
            ["lecturerId"] = lecturer ?? s.LecturerA,
            ["hallId"] = hall ?? s.NextHall(),
            ["dayOfWeek"] = day,
            ["startTime"] = start,
            ["endTime"] = end,
            ["sessionType"] = "LECTURE",
            ["recurrence"] = "WEEKLY",
            ["isOnline"] = false,
            ["groupNumber"] = null,
        };

    private static async Task<JsonElement> Ok(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == status, $"{response.StatusCode}: {body}");
        return body;
    }

    private static async Task<Guid> CreateAsync(HttpClient client, Dictionary<string, object?> body) =>
        (await Ok(await client.PostAsJsonAsync(Sessions, body), HttpStatusCode.Created)).GetProperty("id").GetGuid();

    private static async Task<List<JsonElement>> ProblemsAsync(HttpClient client, Scenario s) =>
        (await Ok(await client.GetAsync($"/api/v1/clashes?semesterId={s.SemesterId}"))).EnumerateArray().ToList();

    private static async Task<JsonElement> FixesAsync(HttpClient client, string problemId) =>
        await Ok(await client.GetAsync($"/api/v1/clashes/{problemId}/fixes"));

    /// <summary>A lecturer of the test's own (allocated to IN2101), so availability changes affect no other test.</summary>
    private async Task<Guid> OwnLecturerAsync(Scenario s, params LecturerAvailability[] away)
    {
        var lecturer = new Lecturer
        {
            FullName = $"Test {Guid.NewGuid().ToString()[..8]}", Title = "Dr.",
            DepartmentId = SeedIds.For("department:IT"), MaxWeeklyHours = 40,
        };

        await factory.WithDbAsync(async db =>
        {
            db.Lecturers.Add(lecturer);
            db.Allocations.Add(new Allocation { OfferingId = s.It2101, LecturerId = lecturer.Id, WeeklyHours = 4 });
            foreach (var window in away)
            {
                window.LecturerId = lecturer.Id;
                db.LecturerAvailability.Add(window);
            }
            await db.SaveChangesAsync();
        });

        return lecturer.Id;
    }

    [Fact]
    public async Task A_clean_semester_has_no_problems()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        await CreateAsync(client, Body(s));

        Assert.Empty(await ProblemsAsync(client, s));
    }

    [Fact]
    public async Task Maintenance_on_one_date_lists_that_class_and_its_one_class_fix_moves_it()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        var hall = s.NextHall();
        await CreateAsync(client, Body(s, hall));

        var week3 = s.FirstMonday.AddDays(14);
        await factory.WithDbAsync(async db =>
        {
            db.HallMaintenance.Add(new HallMaintenance
            {
                HallId = hall, Reason = "Projector repair",
                StartsAt = SriLankaTime.ToUtc(week3, new(8, 0)), EndsAt = SriLankaTime.ToUtc(week3, new(12, 0)),
            });
            await db.SaveChangesAsync();
        });

        var problem = Assert.Single(await ProblemsAsync(client, s));
        Assert.Equal("MAINTENANCE", problem.GetProperty("code").GetString());
        Assert.Equal("WARNING", problem.GetProperty("severity").GetString());
        Assert.False(problem.GetProperty("affectsEveryDate").GetBoolean());
        Assert.Equal(week3.ToString("yyyy-MM-dd"), Assert.Single(problem.GetProperty("dates").EnumerateArray()).GetString());

        var fixes = await FixesAsync(client, problem.GetProperty("id").GetString()!);
        var fix = fixes.GetProperty("fixes")[0];
        Assert.Equal("ONE_CLASS", fix.GetProperty("kind").GetString());
        Assert.True(fix.GetProperty("applyNow").GetBoolean());
        Assert.Equal(JsonValueKind.Null, fix.GetProperty("sessionUpdate").ValueKind);
        Assert.NotEqual(hall, fix.GetProperty("hallId").GetGuid());
        Assert.Contains("one class only", fixes.GetProperty("note").GetString());

        // Applying it moves just that class (Member 5's reschedule), and the problem is gone.
        await Ok(await client.PostAsJsonAsync(
            $"/api/v1/occurrences/{fix.GetProperty("occurrenceId").GetGuid()}/reschedule", new
            {
                date = fix.GetProperty("date").GetString(),
                startTime = fix.GetProperty("startTime").GetString(),
                endTime = fix.GetProperty("endTime").GetString(),
                hallId = fix.GetProperty("hallId").GetGuid(),
                reason = "Projector repair in the usual hall",
            }));

        Assert.Empty(await ProblemsAsync(client, s));
    }

    [Fact]
    public async Task Applying_the_first_fix_for_an_unavailable_lecturer_removes_the_problem()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        var lecturer = await OwnLecturerAsync(s);
        var sessionId = await CreateAsync(client, Body(s, lecturer: lecturer));

        // The lecturer becomes unavailable on Monday mornings after the session was made.
        await factory.WithDbAsync(async db =>
        {
            db.LecturerAvailability.Add(new LecturerAvailability
            {
                LecturerId = lecturer, DayOfWeek = DayOfWeek.Monday,
                StartTime = new(8, 0), EndTime = new(12, 30), Available = false, Reason = "Board meetings",
            });
            await db.SaveChangesAsync();
        });

        var problem = Assert.Single(await ProblemsAsync(client, s));
        Assert.Equal("LECTURER_UNAVAILABLE", problem.GetProperty("code").GetString());
        Assert.True(problem.GetProperty("affectsEveryDate").GetBoolean());

        var fixes = (await FixesAsync(client, problem.GetProperty("id").GetString()!)).GetProperty("fixes");
        Assert.DoesNotContain(fixes.EnumerateArray(), f => f.GetProperty("kind").GetString() == "OTHER_HALL");
        var first = fixes[0];
        Assert.Equal(1, first.GetProperty("rank").GetInt32());
        Assert.True(first.GetProperty("applyNow").GetBoolean());

        await Ok(await client.PutAsJsonAsync($"{Sessions}/{sessionId}", first.GetProperty("sessionUpdate")));

        Assert.Empty(await ProblemsAsync(client, s));
    }

    [Fact]
    public async Task A_hall_too_small_is_fixed_with_another_hall_first()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        var small = new Hall
        {
            Name = $"Small Room {Guid.NewGuid().ToString()[..8]}", Capacity = 30, HallType = HallType.LectureHall,
            Building = new Building { Name = $"Small Building {Guid.NewGuid().ToString()[..8]}" },
        };
        await factory.WithDbAsync(async db => { db.Halls.Add(small); await db.SaveChangesAsync(); });

        // Saved despite the warning (100 students in 30 seats): warnings do not block.
        await CreateAsync(client, Body(s, small.Id));

        var problem = Assert.Single(await ProblemsAsync(client, s));
        Assert.Equal("HALL_TOO_SMALL", problem.GetProperty("code").GetString());
        Assert.Equal(small.Name, problem.GetProperty("hallName").GetString());

        var first = (await FixesAsync(client, problem.GetProperty("id").GetString()!)).GetProperty("fixes")[0];
        Assert.Equal("OTHER_HALL", first.GetProperty("kind").GetString());
        Assert.Equal("MONDAY", first.GetProperty("dayOfWeek").GetString());
        Assert.Equal("08:15:00", first.GetProperty("startTime").GetString());
        Assert.Equal(first.GetProperty("hallId").GetGuid(), first.GetProperty("sessionUpdate").GetProperty("hallId").GetGuid());
    }

    [Fact]
    public async Task A_class_moved_too_close_to_a_two_hour_class_is_blocking()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        await CreateAsync(client, Body(s));
        var later = await CreateAsync(client, Body(s, lecturer: s.LecturerB, start: "13:15:00", end: "14:15:00", offering: s.It2111));

        // Moved behind the API's back to 10:15, straight after the 08:15-10:15 class.
        var week3 = s.FirstMonday.AddDays(14);
        await factory.WithDbAsync(async db =>
        {
            var row = await db.Occurrences.SingleAsync(o => o.SessionId == later && o.Date == week3);
            row.StartsAt = SriLankaTime.ToUtc(week3, new(10, 15));
            row.EndsAt = SriLankaTime.ToUtc(week3, new(11, 15));
            await db.SaveChangesAsync();
        });

        var problem = Assert.Single(await ProblemsAsync(client, s));
        Assert.Equal("GAP_REQUIRED", problem.GetProperty("code").GetString());
        Assert.Equal("BLOCKING", problem.GetProperty("severity").GetString());
        Assert.Equal(later, problem.GetProperty("sessionId").GetGuid());
        Assert.False(problem.GetProperty("affectsEveryDate").GetBoolean());
    }

    [Fact]
    public async Task A_session_with_no_classes_is_blocking()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        var sessionId = await CreateAsync(client, Body(s));

        await factory.WithDbAsync(async db =>
        {
            db.Occurrences.RemoveRange(db.Occurrences.Where(o => o.SessionId == sessionId));
            await db.SaveChangesAsync();
        });

        var problem = Assert.Single(await ProblemsAsync(client, s));
        Assert.Equal("NO_CLASSES", problem.GetProperty("code").GetString());
        Assert.Equal("BLOCKING", problem.GetProperty("severity").GetString());
        Assert.Empty(problem.GetProperty("dates").EnumerateArray());
    }

    [Fact]
    public async Task Unknown_problems_give_404_and_bad_queries_400()
    {
        var client = await factory.ClientAsync();

        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/v1/clashes/{Guid.NewGuid()}-HALL_TOO_SMALL/fixes")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/clashes/nonsense/fixes")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/clashes")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.GetAsync($"/api/v1/clashes?semesterId={Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Only_admins_and_coordinators_see_problems()
    {
        var s = await factory.CreateScenarioAsync();
        var coordinator = await factory.ClientAsync(PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);
        var student = await factory.ClientAsync(PostgresApiFactory.StudentEmail, PostgresApiFactory.StudentPassword);
        var url = $"/api/v1/clashes?semesterId={s.SemesterId}";

        Assert.Equal(HttpStatusCode.OK, (await coordinator.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(url)).StatusCode);
    }
}
