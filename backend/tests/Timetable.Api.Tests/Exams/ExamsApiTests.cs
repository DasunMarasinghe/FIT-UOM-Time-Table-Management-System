using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Contracts.Auth;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Tests.Infrastructure;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Tests.Exams;

/// <summary>
/// CA exams against real PostgreSQL. Each test has its own far-future semester (see
/// <see cref="PostgresApiFactory.CreateScenarioAsync"/>) and its own batch of students, so
/// tests never share rooms, times or students.
/// </summary>
public class ExamsApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private const string Exams = "/api/v1/exams";
    private const string Password = "TestUser123";
    private static int _nextIntakeYear = 3000 + Random.Shared.Next(0, 5000);

    // ---------- helpers ----------

    /// <summary>A new batch taking IN2101 in the scenario's semester, taught by Dr. Perera unless another lecturer is given.</summary>
    private sealed record ExamBatch(Guid BatchId, Guid OfferingId, List<string> StudentIds);

    /// <param name="withoutIndex">How many extra students have no index number.</param>
    private async Task<ExamBatch> BatchAsync(Scenario s, int students, int withoutIndex = 0, Guid? lecturer = null)
    {
        var batch = new Batch
        {
            Name = $"Exam Test {Guid.NewGuid():N}"[..24], DegreeProgrammeId = SeedIds.For("programme:IT"),
            // (programme, intake year) is unique, so each test batch takes its own year,
            // far from the seeded batches.
            IntakeYear = Interlocked.Increment(ref _nextIntakeYear), Size = students + withoutIndex,
        };
        var offering = new Offering
        {
            SemesterId = s.SemesterId, SubjectId = SeedIds.For("subject:IN2101"), Batch = batch,
            ExpectedStudents = batch.Size,
        };
        var allocation = new Allocation
        { Offering = offering, LecturerId = lecturer ?? s.LecturerA, WeeklyHours = 2, Role = AllocationRole.Main };

        // Index numbers unique across tests: a random prefix, then a running number.
        var prefix = Random.Shared.Next(100, 999);
        var users = Enumerable.Range(1, students + withoutIndex).Select(n =>
        {
            var email = $"exam-{Guid.NewGuid():N}@test.local";
            return new ApplicationUser
            {
                UserName = email, NormalizedUserName = email.ToUpperInvariant(),
                Email = email, NormalizedEmail = email.ToUpperInvariant(),
                FullName = $"Student {n:000}", BatchId = batch.Id,
                IndexNumber = n <= students ? $"{prefix}{n:0000}{(char)('A' + (n - 1) % 26)}" : null,
                SecurityStamp = Guid.NewGuid().ToString(),
            };
        }).ToList();

        await factory.WithDbAsync(async db =>
        {
            db.AddRange(batch, offering, allocation);
            db.Users.AddRange(users);
            await db.SaveChangesAsync();
        });

        return new ExamBatch(batch.Id, offering.Id, users.Select(u => u.Id).ToList());
    }

    private async Task<HttpClient> LecturerAsync(Guid lecturerId)
    {
        var email = $"lecturer-{Guid.NewGuid():N}@test.local";
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = email, Email = email, FullName = "Test Lecturer" };
            Assert.True((await users.CreateAsync(user, Password)).Succeeded);
            await users.AddToRoleAsync(user, Roles.Lecturer);
            await factory.WithDbAsync(db => db.Lecturers.Where(l => l.Id == lecturerId)
                .ExecuteUpdateAsync(l => l.SetProperty(x => x.UserId, user.Id)));
        }

        var client = factory.CreateClient();
        var auth = await (await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password }))
            .Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
        return client;
    }

    private Task<HttpClient> CoordinatorAsync() =>
        factory.ClientAsync(PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);

    /// <summary>Week 3 of the scenario (Monday to Friday), in IT labs.</summary>
    private static object OptionsBody(Scenario s, Guid offeringId, int minutes = 90) => new
    {
        offeringId,
        durationMinutes = minutes,
        venueType = "COMPUTER_LAB",
        from = s.FirstMonday.AddDays(14).ToString("yyyy-MM-dd"),
        to = s.FirstMonday.AddDays(18).ToString("yyyy-MM-dd"),
    };

    private static object BookBody(Guid offeringId, JsonElement option, int minutes = 90, IEnumerable<Guid>? halls = null) => new
    {
        offeringId,
        durationMinutes = minutes,
        venueType = "COMPUTER_LAB",
        date = option.GetProperty("date").GetString(),
        startTime = option.GetProperty("startTime").GetString(),
        hallIds = halls ?? RoomIds(option),
    };

    private static List<Guid> RoomIds(JsonElement withRooms) =>
        withRooms.GetProperty("rooms").EnumerateArray().Select(r => r.GetProperty("hallId").GetGuid()).ToList();

    private static async Task<JsonElement> Ok(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == status, $"{response.StatusCode}: {body}");
        return body;
    }

    private static async Task Problem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == status, $"{response.StatusCode}: {body}");
        Assert.Equal(code, body.GetProperty("code").GetString());
    }

    private async Task<JsonElement> OptionsAsync(HttpClient client, Scenario s, Guid offeringId) =>
        await Ok(await client.PostAsJsonAsync($"{Exams}/options", OptionsBody(s, offeringId)));

    // ---------- tests ----------

    [Fact]
    public async Task The_allocated_lecturer_books_an_exam_and_the_batch_is_seated_by_index_number()
    {
        var s = await factory.CreateScenarioAsync();
        var batch = await BatchAsync(s, students: 150, withoutIndex: 2);
        var lecturer = await LecturerAsync(s.LecturerA);

        var options = await OptionsAsync(lecturer, s, batch.OfferingId);
        Assert.Equal(152, options.GetProperty("students").GetInt32());
        Assert.Equal(2, options.GetProperty("missingIndexNumbers").GetInt32());
        var best = options.GetProperty("options")[0];
        Assert.True(best.GetProperty("totalSeats").GetInt32() >= 152);

        var booked = await Ok(await lecturer.PostAsJsonAsync(Exams, BookBody(batch.OfferingId, best)), HttpStatusCode.Created);
        Assert.Equal(2, booked.GetProperty("unseatedStudents").GetArrayLength());

        var exam = booked.GetProperty("exam");
        Assert.Equal("SCHEDULED", exam.GetProperty("status").GetString());
        Assert.Equal(150, exam.GetProperty("seatedStudents").GetInt32());
        Assert.Equal(2, exam.GetProperty("missingIndexNumbers").GetInt32());

        // Every room holds a continuous index range, in order, within its capacity.
        var rooms = exam.GetProperty("rooms").EnumerateArray().ToList();
        Assert.Equal(150, rooms.Sum(r => r.GetProperty("studentCount").GetInt32()));
        Assert.All(rooms, r => Assert.True(r.GetProperty("studentCount").GetInt32() <= r.GetProperty("capacity").GetInt32()));
        for (var i = 1; i < rooms.Count; i++)
        {
            Assert.True(string.CompareOrdinal(
                rooms[i - 1].GetProperty("lastIndex").GetString(), rooms[i].GetProperty("firstIndex").GetString()) < 0);
        }

        var id = exam.GetProperty("id").GetGuid();
        await factory.WithDbAsync(async db =>
        {
            var saved = await db.ExamBookings.Include(e => e.Rooms).SingleAsync(e => e.Id == id);
            var session = await db.Sessions.Include(x => x.Occurrences).SingleAsync(x => x.Id == saved.SessionId);
            Assert.Equal(SessionSource.Exam, session.Source);
            Assert.Equal(Recurrence.Once, session.Recurrence);

            // Every room is a class in the timetable, tagged with the exam.
            Assert.Equal(saved.Rooms.Count, session.Occurrences.Count);
            Assert.All(session.Occurrences, o => Assert.Equal((id, batch.BatchId), (o.ExamBookingId!.Value, o.BatchId)));
            Assert.Equal(session.Occurrences.Select(o => o.Id).Order(), saved.Rooms.Select(r => r.OccurrenceId!.Value).Order());
        });

        // The lecturer sees it in the list and opens it.
        var list = await Ok(await lecturer.GetAsync($"{Exams}?offeringId={batch.OfferingId}"));
        Assert.Equal(1, list.GetProperty("total").GetInt32());
        await Ok(await lecturer.GetAsync($"{Exams}/{id}"));
    }

    [Fact]
    public async Task A_lecturer_who_is_not_allocated_gets_403()
    {
        var s = await factory.CreateScenarioAsync();
        var batch = await BatchAsync(s, students: 30);
        var outsider = await LecturerAsync(s.Unallocated);

        await Problem(await outsider.PostAsJsonAsync($"{Exams}/options", OptionsBody(s, batch.OfferingId)),
            HttpStatusCode.Forbidden, "NOT_ALLOCATED");
    }

    [Fact]
    public async Task A_batch_with_no_index_numbers_cannot_be_seated()
    {
        var s = await factory.CreateScenarioAsync();
        var batch = await BatchAsync(s, students: 0, withoutIndex: 5);
        var coordinator = await CoordinatorAsync();

        await Problem(await coordinator.PostAsJsonAsync($"{Exams}/options", OptionsBody(s, batch.OfferingId)),
            HttpStatusCode.BadRequest, "MISSING_INDEX_NUMBERS");
    }

    [Fact]
    public async Task Booking_is_refused_safely_when_a_room_was_taken_meanwhile()
    {
        var s = await factory.CreateScenarioAsync();
        var batch = await BatchAsync(s, students: 40);
        var coordinator = await CoordinatorAsync();
        var option = (await OptionsAsync(coordinator, s, batch.OfferingId)).GetProperty("options")[0];
        var room = RoomIds(option)[0];
        var date = DateOnly.Parse(option.GetProperty("date").GetString()!);
        var start = TimeOnly.Parse(option.GetProperty("startTime").GetString()!);

        // Meanwhile another subject's class is booked in that lab at that time.
        await Ok(await coordinator.PostAsJsonAsync("/api/v1/sessions", new Dictionary<string, object?>
        {
            ["offeringId"] = s.Itm2101, ["lecturerId"] = s.LecturerC, ["hallId"] = room,
            ["dayOfWeek"] = date.DayOfWeek.ToString().ToUpperInvariant(),
            ["startTime"] = start.ToString("HH:mm:ss"), ["endTime"] = start.AddHours(1).ToString("HH:mm:ss"),
            ["sessionType"] = "LAB", ["recurrence"] = "ONCE", ["onceDate"] = date.ToString("yyyy-MM-dd"),
        }), HttpStatusCode.Created);

        await Problem(await coordinator.PostAsJsonAsync(Exams, BookBody(batch.OfferingId, option)),
            HttpStatusCode.Conflict, "EXAM_CLASH");

        // Nothing was saved.
        await factory.WithDbAsync(async db =>
            Assert.False(await db.ExamBookings.AnyAsync(e => e.OfferingId == batch.OfferingId)));
    }

    [Fact]
    public async Task Every_room_of_an_exam_is_a_class_that_nothing_else_can_take()
    {
        var s = await factory.CreateScenarioAsync();
        var first = await BatchAsync(s, students: 150);
        // Another lecturer, so only the room can stand in the way.
        var second = await BatchAsync(s, students: 20, lecturer: s.LecturerB);
        var coordinator = await CoordinatorAsync();

        var option = (await OptionsAsync(coordinator, s, first.OfferingId)).GetProperty("options")[0];
        var rooms = RoomIds(option);
        Assert.True(rooms.Count > 1, "150 students need more than one lab.");
        var id = (await Ok(await coordinator.PostAsJsonAsync(Exams, BookBody(first.OfferingId, option)), HttpStatusCode.Created))
            .GetProperty("exam").GetProperty("id").GetGuid();

        // One class per room, all tagged with the exam, each linked from its exam room.
        await factory.WithDbAsync(async db =>
        {
            var classes = await db.Occurrences.Where(o => o.ExamBookingId == id).ToListAsync();
            Assert.Equal(rooms.Order(), classes.Select(o => o.HallId).Order());
            Assert.Single(classes.Select(o => (o.SessionId, o.StartsAt, o.EndsAt, o.LecturerId, o.BatchId)).Distinct());

            var examRooms = await db.ExamRooms.Where(r => r.ExamBookingId == id).ToListAsync();
            Assert.Equal(classes.Select(o => o.Id).Order(), examRooms.Select(r => r.OccurrenceId!.Value).Order());
        });

        var date = DateOnly.Parse(option.GetProperty("date").GetString()!);
        var start = TimeOnly.Parse(option.GetProperty("startTime").GetString()!);

        // An ordinary class cannot be booked into the second room during the exam. Another batch
        // and lecturer, so only the room is shared: HALL_CLASH, nothing else.
        await Problem(await coordinator.PostAsJsonAsync("/api/v1/sessions", new Dictionary<string, object?>
        {
            ["offeringId"] = s.Itm2101, ["lecturerId"] = s.LecturerC, ["hallId"] = rooms[1],
            ["dayOfWeek"] = date.DayOfWeek.ToString().ToUpperInvariant(),
            ["startTime"] = start.ToString("HH:mm:ss"), ["endTime"] = start.AddHours(1).ToString("HH:mm:ss"),
            ["sessionType"] = "LAB", ["recurrence"] = "ONCE", ["onceDate"] = date.ToString("yyyy-MM-dd"),
        }), HttpStatusCode.Conflict, "HALL_CLASH");

        // Nor can another exam take it, and the planner does not offer it.
        await Problem(await coordinator.PostAsJsonAsync(Exams, BookBody(second.OfferingId, option, halls: [rooms[1]])),
            HttpStatusCode.Conflict, "EXAM_CLASH");

        var secondOptions = (await OptionsAsync(coordinator, s, second.OfferingId)).GetProperty("options").EnumerateArray();
        Assert.DoesNotContain(secondOptions, o =>
            o.GetProperty("date").GetString() == option.GetProperty("date").GetString() &&
            o.GetProperty("startTime").GetString() == option.GetProperty("startTime").GetString() &&
            RoomIds(o).Intersect(rooms).Any());

        // Cancelling frees every room, not only the first.
        await Ok(await coordinator.DeleteAsync($"{Exams}/{id}?reason=Moved%20online"));
        await factory.WithDbAsync(async db =>
            Assert.False(await db.Occurrences.AnyAsync(o => o.ExamBookingId == id)));
        await Ok(await coordinator.PostAsJsonAsync(Exams, BookBody(second.OfferingId, option, halls: [rooms[1]])),
            HttpStatusCode.Created);
    }

    [Fact]
    public async Task An_exam_session_cannot_be_edited_from_the_timetable()
    {
        var s = await factory.CreateScenarioAsync();
        var batch = await BatchAsync(s, students: 40);
        var coordinator = await CoordinatorAsync();
        var option = (await OptionsAsync(coordinator, s, batch.OfferingId)).GetProperty("options")[0];
        var id = (await Ok(await coordinator.PostAsJsonAsync(Exams, BookBody(batch.OfferingId, option)), HttpStatusCode.Created))
            .GetProperty("exam").GetProperty("id").GetGuid();
        var date = DateOnly.Parse(option.GetProperty("date").GetString()!);
        var start = TimeOnly.Parse(option.GetProperty("startTime").GetString()!);

        await Problem(await coordinator.PutAsJsonAsync($"/api/v1/sessions/{await SessionOfAsync(id)}", new Dictionary<string, object?>
        {
            ["offeringId"] = batch.OfferingId, ["lecturerId"] = s.LecturerA, ["hallId"] = RoomIds(option)[0],
            ["dayOfWeek"] = date.DayOfWeek.ToString().ToUpperInvariant(),
            ["startTime"] = start.ToString("HH:mm:ss"), ["endTime"] = start.AddHours(1).ToString("HH:mm:ss"),
            ["sessionType"] = "LAB", ["recurrence"] = "ONCE", ["onceDate"] = date.ToString("yyyy-MM-dd"),
        }), HttpStatusCode.Conflict, "EXAM_SESSION");
    }

    [Fact]
    public async Task A_multi_room_exam_is_one_block_in_the_timetable_builder_and_cannot_be_deleted_there()
    {
        var s = await factory.CreateScenarioAsync();
        var batch = await BatchAsync(s, students: 150);
        var coordinator = await CoordinatorAsync();
        var option = (await OptionsAsync(coordinator, s, batch.OfferingId)).GetProperty("options")[0];
        var rooms = RoomIds(option);
        Assert.True(rooms.Count > 1, "150 students need more than one lab.");
        var id = (await Ok(await coordinator.PostAsJsonAsync(Exams, BookBody(batch.OfferingId, option)), HttpStatusCode.Created))
            .GetProperty("exam").GetProperty("id").GetGuid();
        var sessionId = await SessionOfAsync(id);

        async Task<List<JsonElement>> ExamSessionsAsync(string filter)
        {
            var page = await Ok(await coordinator.GetAsync($"/api/v1/sessions?semesterId={s.SemesterId}&{filter}"));
            return page.GetProperty("items").EnumerateArray()
                .Where(x => x.GetProperty("source").GetString() == "EXAM").ToList();
        }

        // The batch and lecturer views show the exam once: one class, in every room, linked to the exam.
        foreach (var filter in new[] { $"batchId={batch.BatchId}", $"lecturerId={s.LecturerA}" })
        {
            var exam = Assert.Single(await ExamSessionsAsync(filter));
            Assert.Equal(sessionId, exam.GetProperty("id").GetGuid());
            Assert.Equal(1, exam.GetProperty("classCount").GetInt32());
            Assert.Equal(rooms.Count, exam.GetProperty("roomCount").GetInt32());
            Assert.Equal(id, exam.GetProperty("examId").GetGuid());
        }

        // Every room's hall view shows it, not only the first room's.
        foreach (var room in rooms)
        {
            Assert.Equal(sessionId, Assert.Single(await ExamSessionsAsync($"hallId={room}")).GetProperty("id").GetGuid());
        }

        // Deleting it from the timetable builder would leave the exam SCHEDULED with no rooms: refused.
        await Problem(await coordinator.DeleteAsync($"/api/v1/sessions/{sessionId}"), HttpStatusCode.Conflict, "EXAM_SESSION");
        await factory.WithDbAsync(async db =>
            Assert.Equal(rooms.Count, await db.Occurrences.CountAsync(o => o.ExamBookingId == id)));

        // The CA Exams page still cancels it, freeing every room.
        await Ok(await coordinator.DeleteAsync($"{Exams}/{id}?reason=Moved%20online"));
        await factory.WithDbAsync(async db =>
            Assert.False(await db.Occurrences.AnyAsync(o => o.ExamBookingId == id)));
        Assert.Empty(await ExamSessionsAsync($"batchId={batch.BatchId}"));
    }

    [Fact]
    public async Task Cancelling_frees_the_rooms_and_keeps_the_reason()
    {
        var s = await factory.CreateScenarioAsync();
        var batch = await BatchAsync(s, students: 40);
        var coordinator = await CoordinatorAsync();
        var option = (await OptionsAsync(coordinator, s, batch.OfferingId)).GetProperty("options")[0];
        var id = (await Ok(await coordinator.PostAsJsonAsync(Exams, BookBody(batch.OfferingId, option)), HttpStatusCode.Created))
            .GetProperty("exam").GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.BadRequest, (await coordinator.DeleteAsync($"{Exams}/{id}")).StatusCode);

        var cancelled = await Ok(await coordinator.DeleteAsync($"{Exams}/{id}?reason=Lab%20upgrade"));
        Assert.Equal("CANCELLED", cancelled.GetProperty("status").GetString());
        Assert.Equal("Lab upgrade", cancelled.GetProperty("cancelReason").GetString());

        // The same time and rooms can be booked again.
        await Ok(await coordinator.PostAsJsonAsync(Exams, BookBody(batch.OfferingId, option)), HttpStatusCode.Created);
        await Problem(await coordinator.DeleteAsync($"{Exams}/{id}?reason=Again"), HttpStatusCode.Conflict, "INVALID_STATUS");
    }

    [Fact]
    public async Task Moving_books_the_new_time_and_releases_the_old_class()
    {
        var s = await factory.CreateScenarioAsync();
        var batch = await BatchAsync(s, students: 40);
        var coordinator = await CoordinatorAsync();
        var options = (await OptionsAsync(coordinator, s, batch.OfferingId)).GetProperty("options");
        var booked = await Ok(await coordinator.PostAsJsonAsync(Exams, BookBody(batch.OfferingId, options[0])), HttpStatusCode.Created);
        var id = booked.GetProperty("exam").GetProperty("id").GetGuid();
        var oldSession = await SessionOfAsync(id);

        // Search again for the move: the exam's own time no longer blocks its rooms.
        var later = (await OptionsAsync(coordinator, s, batch.OfferingId)).GetProperty("options").EnumerateArray()
            .First(o => o.GetProperty("date").GetString() != options[0].GetProperty("date").GetString());

        var moved = await Ok(await coordinator.PutAsJsonAsync($"{Exams}/{id}", new
        {
            date = later.GetProperty("date").GetString(),
            startTime = later.GetProperty("startTime").GetString(),
            hallIds = RoomIds(later),
        }));
        Assert.Equal(later.GetProperty("date").GetString(), moved.GetProperty("exam").GetProperty("date").GetString());
        Assert.Equal(40, moved.GetProperty("exam").GetProperty("seatedStudents").GetInt32());

        await factory.WithDbAsync(async db =>
        {
            Assert.False(await db.Sessions.AnyAsync(x => x.Id == oldSession));
            Assert.False(await db.Occurrences.AnyAsync(o => o.SessionId == oldSession));
            Assert.Equal(RoomIds(later).Count, await db.ExamRooms.CountAsync(r => r.ExamBookingId == id));
        });
    }

    private async Task<Guid> SessionOfAsync(Guid examId)
    {
        var sessionId = Guid.Empty;
        await factory.WithDbAsync(async db =>
            sessionId = (await db.ExamBookings.SingleAsync(e => e.Id == examId)).SessionId!.Value);
        return sessionId;
    }

    private async Task<List<(string UserId, string Title, string Body, string? Link)>> NoticesAsync(string code, Guid examId, IReadOnlyCollection<string> students)
    {
        var link = $"/exams/{examId}";
        var found = new List<(string, string, string, string?)>();
        await factory.WithDbAsync(async db =>
        {
            var rows = await db.Notifications
                .Where(n => n.Title.Contains(code) && (n.Link == link || students.Contains(n.UserId)))
                .OrderBy(n => n.Id).ToListAsync();
            found.AddRange(rows.Select(n => (n.UserId, n.Title, n.Body, n.Link)));
        });
        return found;
    }

    [Fact]
    public async Task Booking_moving_and_cancelling_tell_the_batch_and_the_staff()
    {
        var s = await factory.CreateScenarioAsync();
        var batch = await BatchAsync(s, students: 40);
        await LecturerAsync(s.LecturerA);
        var lecturerUser = "";
        await factory.WithDbAsync(async db =>
        {
            lecturerUser = (await db.Lecturers.SingleAsync(l => l.Id == s.LecturerA)).UserId!;
            // One student has left: no notice for them, and no seat.
            await db.Users.Where(u => u.Id == batch.StudentIds[0])
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.DeactivatedAt, DateTimeOffset.UtcNow));
        });
        var students = batch.StudentIds.Skip(1).ToList();
        var coordinator = await CoordinatorAsync();
        var options = (await OptionsAsync(coordinator, s, batch.OfferingId)).GetProperty("options");

        var exam = (await Ok(await coordinator.PostAsJsonAsync(Exams, BookBody(batch.OfferingId, options[0])), HttpStatusCode.Created))
            .GetProperty("exam");
        var id = exam.GetProperty("id").GetGuid();
        Assert.Equal(39, exam.GetProperty("seatedStudents").GetInt32());

        await Ok(await coordinator.PutAsJsonAsync($"{Exams}/{id}", new
        {
            date = options[1].GetProperty("date").GetString(),
            startTime = options[1].GetProperty("startTime").GetString(),
            hallIds = RoomIds(options[1]),
        }));
        await Ok(await coordinator.DeleteAsync($"{Exams}/{id}?reason=Moved%20online"));

        var notices = await NoticesAsync("IN2101", id, batch.StudentIds);
        string[] titles = ["CA exam scheduled: IN2101", "CA exam moved: IN2101", "CA exam cancelled: IN2101"];
        Assert.All(students, student => Assert.Equal(titles, notices.Where(n => n.UserId == student).Select(n => n.Title)));
        Assert.Equal(titles, notices.Where(n => n.UserId == lecturerUser).Select(n => n.Title));
        Assert.DoesNotContain(notices, n => n.UserId == batch.StudentIds[0]);

        var room = exam.GetProperty("rooms")[0];
        var first = notices.First(n => n.UserId == students[0]);
        Assert.Equal("/timetable", first.Link);
        Assert.Contains(room.GetProperty("hallName").GetString()!, first.Body);
        Assert.Contains(room.GetProperty("firstIndex").GetString()!, first.Body);
        Assert.Contains("Reason: Moved online", notices.Last(n => n.UserId == students[0]).Body);
    }
}
