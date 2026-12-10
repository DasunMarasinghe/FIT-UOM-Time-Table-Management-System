using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Tests.Infrastructure;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Tests.Reports;

/// <summary>
/// Reports against real PostgreSQL. A hall with no opening-hours limits is open 50.5 hours in a
/// full week (10.5 a day, 8.5 on Thursday with the Union Hour).
/// </summary>
public class ReportsApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private Task<HttpClient> CoordinatorAsync() =>
        factory.ClientAsync(PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);

    /// <summary>IN2101's Monday 08:15–10:15 class; returns the dated class ids in order.</summary>
    private async Task<List<Guid>> WeeklyClassAsync(Scenario s, Guid hall)
    {
        var response = await (await CoordinatorAsync()).PostAsJsonAsync("/api/v1/sessions", new Dictionary<string, object?>
        {
            ["offeringId"] = s.It2101, ["lecturerId"] = s.LecturerA, ["hallId"] = hall,
            ["dayOfWeek"] = "MONDAY", ["startTime"] = "08:15:00", ["endTime"] = "10:15:00",
            ["sessionType"] = "LECTURE", ["recurrence"] = "WEEKLY",
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sessionId = (await response.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("session").GetProperty("id").GetGuid();

        List<Guid> ids = [];
        await factory.WithDbAsync(async db => ids = await db.Occurrences
            .Where(o => o.SessionId == sessionId).OrderBy(o => o.StartsAt).Select(o => o.Id).ToListAsync());
        return ids;
    }

    private async Task CancelAsync(Guid occurrenceId, string reason) =>
        (await (await CoordinatorAsync()).PostAsJsonAsync($"/api/v1/occurrences/{occurrenceId}/cancel", new { reason }))
        .EnsureSuccessStatusCode();

    private async Task<JsonElement> ReportAsync(string path) =>
        await (await CoordinatorAsync()).GetFromJsonAsync<JsonElement>("/api/v1/reports/" + path);

    private static string Day(DateOnly date) => date.ToString("yyyy-MM-dd");

    [Fact]
    public async Task Utilisation_leaves_out_holidays_maintenance_and_cancelled_classes()
    {
        var s = await factory.CreateScenarioAsync();
        var hall = s.NextHall();
        var ids = await WeeklyClassAsync(s, hall);
        var week3 = s.FirstMonday.AddDays(14);
        await CancelAsync(ids[1], "Strike"); // week 3's class
        await factory.WithDbAsync(async db =>
        {
            var tuesday = week3.AddDays(1);
            db.HallMaintenance.Add(new HallMaintenance
            {
                HallId = hall, Reason = "Painting",
                StartsAt = SriLankaTime.ToUtc(tuesday, new TimeOnly(0, 0)),
                EndsAt = SriLankaTime.ToUtc(tuesday.AddDays(1), new TimeOnly(0, 0)),
            });
            await db.SaveChangesAsync();
        });

        var report = await ReportAsync(
            $"utilisation?semesterId={s.SemesterId}&from={Day(s.FirstMonday)}&to={Day(week3.AddDays(4))}");

        var row = report.GetProperty("halls").EnumerateArray().Single(h => h.GetProperty("hallId").GetGuid() == hall);
        var weeks = row.GetProperty("weeks").EnumerateArray()
            .Select(w => (Open: w.GetProperty("openHours").GetDecimal(), Booked: w.GetProperty("bookedHours").GetDecimal()))
            .ToList();
        Assert.Equal((50.5m, 2m), weeks[0]);
        Assert.Equal((40m, 0m), weeks[1]); // Monday was a holiday
        Assert.Equal((40m, 0m), weeks[2]); // Tuesday under maintenance, Monday's class cancelled
        Assert.Equal(2m, row.GetProperty("bookedHours").GetDecimal());
        Assert.Equal("MONDAY", row.GetProperty("peakDay").GetString()); // the only booked class

        var peak = report.GetProperty("peakHours").EnumerateArray().ToList();
        Assert.Equal(20, peak.Count);
        var mondayMorning = peak.Single(p => p.GetProperty("day").GetString() == "MONDAY"
                                             && p.GetProperty("from").GetString() == "08:00:00");
        Assert.True(mondayMorning.GetProperty("usedPercent").GetInt32() > 0);
    }

    [Fact]
    public async Task Changes_are_counted_and_listed_with_reasons_and_exported_safely()
    {
        var s = await factory.CreateScenarioAsync();
        var ids = await WeeklyClassAsync(s, s.NextHall());
        await CancelAsync(ids[0], "=HYPERLINK(\"http://example.com\")");
        (await (await CoordinatorAsync()).PostAsJsonAsync($"/api/v1/occurrences/{ids[1]}/relocate",
            new { hallId = s.NextHall(), reason = "Projector broken" })).EnsureSuccessStatusCode();

        var report = await ReportAsync($"changes?semesterId={s.SemesterId}");
        var totals = report.GetProperty("totals");
        Assert.Equal(1, totals.GetProperty("cancellations").GetInt32());
        Assert.Equal(0, totals.GetProperty("reschedules").GetInt32());
        Assert.Equal(1, totals.GetProperty("relocations").GetInt32());
        Assert.Equal("IN2101", report.GetProperty("bySubject")[0].GetProperty("subjectCode").GetString());
        Assert.Equal(2, report.GetProperty("byWeek").GetArrayLength());
        Assert.Equal("Projector broken", report.GetProperty("changes")[1].GetProperty("reason").GetString());

        // One week only.
        var week1 = await ReportAsync($"changes?semesterId={s.SemesterId}&to={Day(s.FirstMonday.AddDays(4))}");
        Assert.Single(week1.GetProperty("changes").EnumerateArray());

        var client = await CoordinatorAsync();
        var csv = await client.GetAsync($"/api/v1/reports/changes?semesterId={s.SemesterId}&format=csv");
        Assert.Equal("text/csv", csv.Content.Headers.ContentType!.MediaType);
        var text = Encoding.UTF8.GetString(await csv.Content.ReadAsByteArrayAsync());
        Assert.Contains("Date,Time,Subject", text);
        Assert.Contains("Projector broken", text);
        Assert.DoesNotContain(",\"=HYPERLINK", text); // a reason must not run as a formula
        Assert.Contains("'=HYPERLINK", text);

        var pdf = await client.GetAsync($"/api/v1/reports/changes?semesterId={s.SemesterId}&format=pdf");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(await pdf.Content.ReadAsByteArrayAsync(), 0, 4));
    }

    [Fact]
    public async Task Workload_and_utilisation_can_be_exported_and_only_coordinators_and_admins_may()
    {
        var s = await factory.CreateScenarioAsync();
        await WeeklyClassAsync(s, s.NextHall());
        var client = await CoordinatorAsync();

        var workload = await ReportAsync($"workload?semesterId={s.SemesterId}");
        Assert.Contains(workload.GetProperty("lecturers").EnumerateArray(),
            l => l.GetProperty("lecturerId").GetGuid() == s.LecturerA);

        foreach (var report in new[] { "workload", "utilisation" })
        {
            foreach (var format in new[] { "csv", "pdf" })
            {
                var file = await client.GetAsync($"/api/v1/reports/{report}?semesterId={s.SemesterId}&format={format}");
                Assert.Equal(HttpStatusCode.OK, file.StatusCode);
                Assert.EndsWith("." + format, file.Content.Headers.ContentDisposition!.FileName!.Trim('"'));
            }
        }

        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.GetAsync($"/api/v1/reports/changes?semesterId={s.SemesterId}&format=xml")).StatusCode);

        var student = await factory.ClientAsync(PostgresApiFactory.StudentEmail, PostgresApiFactory.StudentPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/api/v1/reports/changes")).StatusCode);
    }
}
