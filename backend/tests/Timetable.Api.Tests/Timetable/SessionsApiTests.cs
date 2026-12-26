using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Identity;
using Timetable.Domain.Timetable;
using OccurrenceRow = Timetable.Api.Domain.Timetable.Occurrence;

namespace Timetable.Api.Tests.Timetable;

/// <summary>Sessions and dated classes against real PostgreSQL. Needs Docker Desktop running.</summary>
public class SessionsApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private const string Sessions = "/api/v1/sessions";

    /// <summary>A weekly Monday lecture, 08:15–10:15, for IN2101 / IT 2024.</summary>
    private static Dictionary<string, object?> Body(
        Scenario s,
        Guid? hallId = null,
        Guid? offeringId = null,
        Guid? lecturerId = null,
        string day = "MONDAY",
        string start = "08:15:00",
        string end = "10:15:00",
        string type = "LECTURE",
        bool isOnline = false,
        int? group = null) => new()
        {
            ["offeringId"] = offeringId ?? s.It2101,
            ["lecturerId"] = lecturerId ?? s.LecturerA,
            ["hallId"] = hallId ?? s.NextHall(),
            ["dayOfWeek"] = day,
            ["startTime"] = start,
            ["endTime"] = end,
            ["sessionType"] = type,
            ["recurrence"] = "WEEKLY",
            ["isOnline"] = isOnline,
            ["groupNumber"] = group,
        };

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>());

    private static async Task<JsonElement> Created(HttpResponseMessage response)
    {
        var body = await Json(response);
        Assert.True(response.StatusCode == HttpStatusCode.Created, $"{response.StatusCode}: {body}");
        return body;
    }

    private static async Task<JsonElement> Problem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await Json(response);
        Assert.True(response.StatusCode == status, $"{response.StatusCode}: {body}");
        Assert.Equal(code, body.GetProperty("code").GetString());
        return body;
    }

    [Fact]
    public async Task Creating_a_weekly_session_creates_a_class_on_every_teaching_monday()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();

        var body = await Created(await client.PostAsJsonAsync(Sessions, Body(s)));

        // 10 weeks, minus the break week and the Poya Monday.
        var session = body.GetProperty("session");
        Assert.Equal(8, session.GetProperty("classCount").GetInt32());
        Assert.Equal("IN2101", session.GetProperty("subjectCode").GetString());
        Assert.Equal("MONDAY", session.GetProperty("dayOfWeek").GetString());

        // At most 62 days per request: weeks 1-9 hold 7 of the 8 classes.
        var to = s.FirstMonday.AddDays(61);
        var classes = await client.GetFromJsonAsync<JsonElement>(
            $"/api/v1/occurrences?from={s.FirstMonday:yyyy-MM-dd}&to={to:yyyy-MM-dd}&batchId={s.ItBatch2024}");

        Assert.Equal(7, classes.GetArrayLength());
        var first = classes[0];
        Assert.Equal(s.FirstMonday.ToString("yyyy-MM-dd"), first.GetProperty("date").GetString());
        Assert.Equal("08:15:00", first.GetProperty("startTime").GetString());
        Assert.Equal("SCHEDULED", first.GetProperty("status").GetString());
        Assert.DoesNotContain(classes.EnumerateArray(),
            c => c.GetProperty("date").GetString() == s.FirstMonday.AddDays(7).ToString("yyyy-MM-dd"));
    }

    [Fact]
    public async Task A_second_class_in_the_same_hall_is_refused_with_every_clash()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        var hall = s.NextHall();
        await Created(await client.PostAsJsonAsync(Sessions, Body(s, hall)));

        var response = await client.PostAsJsonAsync(
            Sessions, Body(s, hall, offeringId: s.Itm2101, lecturerId: s.LecturerB, start: "09:15:00", end: "10:15:00"));

        var problem = await Problem(response, HttpStatusCode.Conflict, "HALL_CLASH");
        Assert.Equal(8, problem.GetProperty("clashes").GetArrayLength());
        Assert.Matches(@"^Test Hall \d+-\d is booked for IN2101", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task The_same_lecturer_cannot_teach_two_classes_at_once()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        await Created(await client.PostAsJsonAsync(Sessions, Body(s)));

        var response = await client.PostAsJsonAsync(Sessions, Body(s, offeringId: s.Itm2101));

        var problem = await Problem(response, HttpStatusCode.Conflict, "LECTURER_CLASH");
        Assert.Contains("Nadeesha Perera is already teaching IN2101",
            problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task A_batch_needs_a_gap_after_a_two_hour_class_unless_one_is_online()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        await Created(await client.PostAsJsonAsync(Sessions, Body(s)));

        var tooSoon = Body(s, offeringId: s.It2111, lecturerId: s.LecturerB, start: "10:15:00", end: "11:15:00");
        await Problem(await client.PostAsJsonAsync(Sessions, tooSoon), HttpStatusCode.Conflict, "GAP_REQUIRED");

        tooSoon["isOnline"] = true;
        await Created(await client.PostAsJsonAsync(Sessions, tooSoon));
    }

    [Fact]
    public async Task Different_groups_can_meet_at_once_but_not_with_the_whole_batch()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();

        await Created(await client.PostAsJsonAsync(Sessions, Body(s, type: "LAB", group: 1)));
        await Created(await client.PostAsJsonAsync(
            Sessions, Body(s, offeringId: s.It2111, lecturerId: s.LecturerB, type: "LAB", group: 2)));

        var wholeBatch = Body(s, offeringId: s.It2111, lecturerId: s.LecturerC);
        await Problem(await client.PostAsJsonAsync(Sessions, wholeBatch), HttpStatusCode.Conflict, "BATCH_CLASH");
    }

    [Theory]
    [InlineData("THURSDAY", "10:30:00", "11:30:00")] // Union Hour
    [InlineData("MONDAY", "12:00:00", "13:00:00")]   // lunch
    [InlineData("SATURDAY", "08:15:00", "09:15:00")]
    [InlineData("MONDAY", "08:15:00", "09:45:00")]   // 90-minute lecture
    public async Task Times_against_the_rules_are_refused(string day, string start, string end)
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();

        var response = await client.PostAsJsonAsync(Sessions, Body(s, day: day, start: start, end: end));

        await Problem(response, HttpStatusCode.BadRequest, "VALIDATION");
    }

    [Fact]
    public async Task Validate_reports_clashes_without_saving()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        var hall = s.NextHall();
        await Created(await client.PostAsJsonAsync(Sessions, Body(s, hall)));

        var check = await Json(await client.PostAsJsonAsync(
            $"{Sessions}/validate", Body(s, hall, offeringId: s.Itm2101, lecturerId: s.LecturerB)));

        Assert.True(check.GetProperty("hasHardClashes").GetBoolean());
        Assert.Equal(8, check.GetProperty("classCount").GetInt32());

        var list = await client.GetFromJsonAsync<JsonElement>($"{Sessions}?semesterId={s.SemesterId}");
        Assert.Equal(1, list.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Updating_moves_the_classes_and_deleting_removes_them()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        var created = await Created(await client.PostAsJsonAsync(Sessions, Body(s)));
        var id = created.GetProperty("id").GetGuid();
        var classIds = await ClassIdsAsync(id);

        var newHall = s.NextHall();
        var update = await client.PutAsJsonAsync($"{Sessions}/{id}", Body(s, newHall, start: "13:15:00", end: "15:15:00"));
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        await factory.WithDbAsync(async db =>
        {
            var rows = await db.Occurrences.Where(o => o.SessionId == id).ToListAsync();
            Assert.Equal(8, rows.Count);
            Assert.All(rows, o => Assert.Equal(newHall, o.HallId));
            Assert.Equal(classIds, rows.Select(o => o.Id).Order().ToList()); // ids kept
        });

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"{Sessions}/{id}")).StatusCode);
        Assert.Empty(await ClassIdsAsync(id));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Sessions}/{id}")).StatusCode);
    }

    [Fact]
    public async Task Asking_for_more_than_62_days_of_classes_is_refused()
    {
        var client = await factory.ClientAsync();

        var response = await client.GetAsync("/api/v1/occurrences?from=2040-01-01&to=2040-03-15");

        await Problem(response, HttpStatusCode.BadRequest, "VALIDATION");
    }

    [Fact]
    public async Task Sessions_and_classes_show_the_real_hall_name()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        var hall = s.NextHall();

        var created = await Created(await client.PostAsJsonAsync(Sessions, Body(s, hall)));
        var hallName = created.GetProperty("session").GetProperty("hallName").GetString();
        Assert.Matches(@"^Test Hall \d+-\d$", hallName);

        var classes = await client.GetFromJsonAsync<JsonElement>(
            $"/api/v1/occurrences?from={s.FirstMonday:yyyy-MM-dd}&to={s.FirstMonday.AddDays(6):yyyy-MM-dd}&hallId={hall}");
        Assert.Equal(hallName, Assert.Single(classes.EnumerateArray()).GetProperty("hallName").GetString());
    }

    [Fact]
    public async Task A_hall_that_does_not_exist_is_refused()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();

        var response = await client.PostAsJsonAsync(Sessions, Body(s, hallId: Guid.NewGuid()));

        var problem = await Problem(response, HttpStatusCode.BadRequest, "VALIDATION");
        Assert.Contains("Hall does not exist.", problem.GetProperty("errors").GetProperty("HallId")[0].GetString());
    }

    [Fact]
    public async Task A_lecturer_must_be_allocated_to_the_offering()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();

        foreach (var url in new[] { Sessions, $"{Sessions}/validate" })
        {
            var response = await client.PostAsJsonAsync(url, Body(s, lecturerId: s.Unallocated));
            var problem = await Problem(response, HttpStatusCode.BadRequest, "LECTURER_NOT_ALLOCATED");
            Assert.Equal("Ms. Dilini Herath is not allocated to IN2101 for IT 2024 Batch. Allocate them first.",
                problem.GetProperty("detail").GetString());
        }

        // An ASSISTANT allocation is enough.
        await Created(await client.PostAsJsonAsync(Sessions, Body(s, lecturerId: s.LecturerC)));
    }

    [Fact]
    public async Task Moving_a_session_to_an_unallocated_lecturer_is_refused()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        var id = (await Created(await client.PostAsJsonAsync(Sessions, Body(s)))).GetProperty("id").GetGuid();

        var response = await client.PutAsJsonAsync($"{Sessions}/{id}", Body(s, lecturerId: s.Unallocated));

        await Problem(response, HttpStatusCode.BadRequest, "LECTURER_NOT_ALLOCATED");
    }

    [Fact]
    public async Task The_offering_of_a_session_cannot_change()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        var id = (await Created(await client.PostAsJsonAsync(Sessions, Body(s)))).GetProperty("id").GetGuid();

        var response = await client.PutAsJsonAsync($"{Sessions}/{id}", Body(s, offeringId: s.It2111));

        await Problem(response, HttpStatusCode.BadRequest, "OFFERING_CHANGE");
    }

    [Fact]
    public async Task Only_signed_in_users_read_and_only_admins_change()
    {
        var s = await factory.CreateScenarioAsync();
        var anonymous = await factory.ClientAsync(email: null);
        var student = await factory.ClientAsync(PostgresApiFactory.StudentEmail, PostgresApiFactory.StudentPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Sessions)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync(Sessions)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.PostAsJsonAsync(Sessions, Body(s))).StatusCode);
    }

    [Fact]
    public async Task The_database_blocks_overlapping_classes_saved_directly()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        var hall = s.NextHall();
        var created = await Created(await client.PostAsJsonAsync(Sessions, Body(s, hall)));
        var sessionId = created.GetProperty("id").GetGuid();

        OccurrenceRow Row(Guid? hallId = null, Guid? lecturer = null, int? group = null, string start = "09:15") => new()
        {
            SessionId = sessionId,
            Date = s.FirstMonday,
            StartsAt = SriLankaTime.ToUtc(s.FirstMonday, TimeOnly.Parse(start)),
            EndsAt = SriLankaTime.ToUtc(s.FirstMonday, TimeOnly.Parse(start)).AddHours(1),
            HallId = hallId ?? s.NextHall(),
            LecturerId = lecturer ?? SeedLecturer("Dilini Herath"),
            BatchId = SeedBatch("AI:2024"),
            GroupNumber = group,
        };

        await AssertExclusion("ex_occurrences_hall", Row(hallId: hall));
        await AssertExclusion("ex_occurrences_lecturer", Row(lecturer: s.LecturerA));
        await AssertExclusion("ex_occurrences_batch", WithBatch(Row(), s.ItBatch2024, group: 3));

        // A class in a hall that does not exist is refused by the foreign key.
        await factory.WithDbAsync(async db =>
        {
            db.Occurrences.Add(Row(hallId: Guid.NewGuid(), start: "17:30"));
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
        });

        // A cancelled class does not hold its hall, and touching times do not overlap.
        await factory.WithDbAsync(async db =>
        {
            db.Occurrences.Add(Row(hallId: hall).WithStatus(OccurrenceStatus.Cancelled));
            db.Occurrences.Add(Row(hallId: hall, start: "10:15"));
            await db.SaveChangesAsync();
        });
    }

    private async Task AssertExclusion(string constraint, OccurrenceRow row)
    {
        await factory.WithDbAsync(async db =>
        {
            db.Occurrences.Add(row);
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            var pg = Assert.IsType<PostgresException>(error.InnerException);
            Assert.Equal(PostgresErrorCodes.ExclusionViolation, pg.SqlState);
            Assert.Equal(constraint, pg.ConstraintName);
        });
    }

    private static OccurrenceRow WithBatch(OccurrenceRow row, Guid batch, int group)
    {
        row.BatchId = batch;
        row.GroupNumber = group;
        return row;
    }

    private async Task<List<Guid>> ClassIdsAsync(Guid sessionId)
    {
        var ids = new List<Guid>();
        await factory.WithDbAsync(async db =>
            ids = await db.Occurrences.Where(o => o.SessionId == sessionId).Select(o => o.Id).OrderBy(i => i).ToListAsync());
        return ids;
    }

    private static Guid SeedLecturer(string name) => Data.Seed.SeedIds.For($"lecturer:{name}");

    private static Guid SeedBatch(string key) => Data.Seed.SeedIds.For($"batch:{key}");

    [Fact]
    public async Task Changes_to_the_active_timetable_tell_the_batch_but_a_draft_stays_quiet()
    {
        var s = await factory.CreateScenarioAsync();
        var client = await factory.ClientAsync();
        var studentId = Guid.NewGuid().ToString();
        await factory.WithDbAsync(async db =>
        {
            db.Users.Add(new ApplicationUser
            {
                Id = studentId, UserName = studentId, NormalizedUserName = studentId.ToUpperInvariant(),
                FullName = "Batch Student", BatchId = s.ItBatch2024,
            });
            await db.SaveChangesAsync();
        });
        async Task<List<(string Title, string Body)>> NoticesAsync()
        {
            var found = new List<(string, string)>();
            await factory.WithDbAsync(async db => found.AddRange(
                (await db.Notifications.Where(n => n.UserId == studentId).OrderBy(n => n.Id).ToListAsync())
                .Select(n => (n.Title, n.Body))));
            return found;
        }

        var body = Body(s);
        var id = (await Created(await client.PostAsJsonAsync(Sessions, body))).GetProperty("session").GetProperty("id").GetGuid();
        Assert.Empty(await NoticesAsync());

        // Only one semester can be ACTIVE: borrow the place of the seeded one.
        var wasActive = Guid.Empty;
        await factory.WithDbAsync(async db =>
        {
            var active = await db.Semesters.SingleOrDefaultAsync(x => x.Status == SemesterStatus.Active);
            if (active is not null) (wasActive, active.Status) = (active.Id, SemesterStatus.Draft);
            await db.SaveChangesAsync();
            (await db.Semesters.SingleAsync(x => x.Id == s.SemesterId)).Status = SemesterStatus.Active;
            await db.SaveChangesAsync();
        });
        try
        {
            // Saving with nothing changed is not news.
            Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"{Sessions}/{id}", body)).StatusCode);
            body["dayOfWeek"] = "TUESDAY";
            Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"{Sessions}/{id}", body)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"{Sessions}/{id}")).StatusCode);

            var notices = await NoticesAsync();
            Assert.Equal(["IN2101 timetable changed", "IN2101 class removed"], notices.Select(n => n.Title));
            Assert.Contains("from every Monday, 08:15–10:15", notices[0].Body);
            Assert.Contains("to every Tuesday, 08:15–10:15", notices[0].Body);
        }
        finally
        {
            await factory.WithDbAsync(async db =>
            {
                (await db.Semesters.SingleAsync(x => x.Id == s.SemesterId)).Status = SemesterStatus.Draft;
                await db.SaveChangesAsync();
                if (await db.Semesters.FindAsync(wasActive) is { } before) before.Status = SemesterStatus.Active;
                await db.SaveChangesAsync();
            });
        }
    }
}

internal static class OccurrenceRowExtensions
{
    public static OccurrenceRow WithStatus(this OccurrenceRow row, OccurrenceStatus status)
    {
        row.Status = status;
        return row;
    }
}
