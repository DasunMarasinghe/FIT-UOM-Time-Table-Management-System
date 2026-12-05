using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Timetable.Api.Tests.Timetable;

/// <summary>A student only ever sees their own batch's classes. Needs Docker Desktop running.</summary>
public class StudentTimetableApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private static Dictionary<string, object?> Weekly(Guid offeringId, Guid lecturerId, string day, Guid hallId) => new()
    {
        ["offeringId"] = offeringId,
        ["lecturerId"] = lecturerId,
        ["hallId"] = hallId,
        ["dayOfWeek"] = day,
        ["startTime"] = "08:15:00",
        ["endTime"] = "10:15:00",
        ["sessionType"] = "LECTURE",
        ["recurrence"] = "WEEKLY",
    };

    [Fact]
    public async Task A_student_gets_only_their_own_batch_classes()
    {
        var s = await factory.CreateScenarioAsync();
        var admin = await factory.ClientAsync();

        // One IT 2024 class on Monday, one ITM 2024 class on Tuesday.
        var it = await admin.PostAsJsonAsync("/api/v1/sessions", Weekly(s.It2101, s.LecturerA, "MONDAY", s.NextHall()));
        var itm = await admin.PostAsJsonAsync("/api/v1/sessions", Weekly(s.Itm2101, s.LecturerB, "TUESDAY", s.NextHall()));
        Assert.Equal(HttpStatusCode.Created, it.StatusCode);
        Assert.Equal(HttpStatusCode.Created, itm.StatusCode);

        // The fixture's student goes into IT 2024.
        await factory.WithDbAsync(db => db.Users
            .Where(u => u.Email == PostgresApiFactory.StudentEmail)
            .ExecuteUpdateAsync(u => u.SetProperty(x => x.BatchId, s.ItBatch2024)));

        var student = await factory.ClientAsync(PostgresApiFactory.StudentEmail, PostgresApiFactory.StudentPassword);
        var from = s.FirstMonday.ToString("yyyy-MM-dd");
        var to = s.FirstMonday.AddDays(20).ToString("yyyy-MM-dd");

        // Asking for another batch does nothing: the batch always comes from the account.
        var classes = await student.GetFromJsonAsync<JsonElement>(
            $"/api/v1/student/occurrences?from={from}&to={to}&batchId={Guid.NewGuid()}");

        var rows = classes.EnumerateArray().ToList();
        Assert.NotEmpty(rows);
        Assert.All(rows, row =>
        {
            Assert.Equal(s.ItBatch2024, row.GetProperty("batchId").GetGuid());
            Assert.Equal("MONDAY", DateOnly.Parse(row.GetProperty("date").GetString()!).DayOfWeek.ToString().ToUpperInvariant());
        });
    }
}
