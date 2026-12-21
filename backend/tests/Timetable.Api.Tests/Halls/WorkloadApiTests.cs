using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Halls;
using Timetable.Application.Halls;
using Timetable.Domain.Timetable;
using OccurrenceRow = Timetable.Api.Domain.Timetable.Occurrence;

namespace Timetable.Api.Tests.Halls;

/// <summary>Lecturer workload and the weekly-hours check (Member 4). Needs PostgreSQL in Docker.</summary>
public class WorkloadApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private const string Sessions = "/api/v1/sessions";

    private async Task<Lecturer> NewLecturerAsync(int maxHours = 10)
    {
        var lecturer = new Lecturer
        {
            FullName = $"Load {Guid.NewGuid().ToString()[..8]}",
            Title = "Dr.",
            DepartmentId = SeedIds.For("department:IT"),
            MaxWeeklyHours = maxHours,
        };

        await factory.WithDbAsync(async db =>
        {
            db.Add(lecturer);
            await db.SaveChangesAsync();
        });

        return lecturer;
    }

    /// <summary>A weekly Monday lecture, 08:15–10:15, for IN2101 / IT 2024.</summary>
    private static Dictionary<string, object?> Body(
        Scenario s, Guid lecturerId, string day = "MONDAY", Guid? offeringId = null) => new()
        {
            ["offeringId"] = offeringId ?? s.It2101,
            ["lecturerId"] = lecturerId,
            ["hallId"] = s.NextHall(),
            ["dayOfWeek"] = day,
            ["startTime"] = "08:15:00",
            ["endTime"] = "10:15:00",
            ["sessionType"] = "LECTURE",
            ["recurrence"] = "WEEKLY",
            ["isOnline"] = false,
            ["groupNumber"] = null,
        };

    /// <summary>Sessions need the lecturer to be allocated to the offering.</summary>
    private Task AllocateAsync(Guid offeringId, Guid lecturerId, int hours = 2) => factory.WithDbAsync(async db =>
    {
        db.Add(new Allocation { OfferingId = offeringId, LecturerId = lecturerId, WeeklyHours = hours });
        await db.SaveChangesAsync();
    });

    private async Task<Guid> CreateSessionAsync(Scenario s, Guid lecturerId)
    {
        var client = await factory.ClientAsync();
        var response = await client.PostAsJsonAsync(Sessions, Body(s, lecturerId));
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == HttpStatusCode.Created, json.ToString());
        return json.GetProperty("session").GetProperty("id").GetGuid();
    }

    private async Task<JsonElement> GetAsync(string url)
    {
        var client = await factory.ClientAsync(
            PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);
        var response = await client.GetAsync(url);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == HttpStatusCode.OK, json.ToString());
        return json;
    }

    private async Task<JsonElement> WorkloadOfAsync(Scenario s, Lecturer lecturer)
    {
        var page = await GetAsync(
            $"/api/v1/workload?semesterId={s.SemesterId}&search={Uri.EscapeDataString(lecturer.FullName)}");
        return Assert.Single(page.GetProperty("items").EnumerateArray());
    }

    private static decimal Hours(JsonElement workload, DateOnly monday) =>
        workload.GetProperty("weeks").EnumerateArray()
            .Single(w => w.GetProperty("weekStart").GetString() == monday.ToString("yyyy-MM-dd"))
            .GetProperty("hours").GetDecimal();

    [Fact]
    public async Task Weekly_hours_follow_the_classes_as_they_are_cancelled_and_added()
    {
        var s = await factory.CreateScenarioAsync();
        var lecturer = await NewLecturerAsync(maxHours: 10);
        await AllocateAsync(s.It2101, lecturer.Id);
        var sessionId = await CreateSessionAsync(s, lecturer.Id);

        var before = await WorkloadOfAsync(s, lecturer);
        Assert.Equal(2m, Hours(before, s.FirstMonday));
        Assert.Equal(0m, Hours(before, s.FirstMonday.AddDays(7))); // the Poya Monday
        Assert.Equal(1.78m, before.GetProperty("averageWeekHours").GetDecimal()); // 16 h over 9 teaching weeks

        // Cancel the first class, and add a 3-hour extra class in the third week.
        await factory.WithDbAsync(async db =>
        {
            var first = await db.Occurrences.SingleAsync(o => o.SessionId == sessionId && o.Date == s.FirstMonday);
            first.Status = OccurrenceStatus.Cancelled;

            var date = s.FirstMonday.AddDays(15); // Tuesday of week 3
            db.Occurrences.Add(new OccurrenceRow
            {
                SessionId = sessionId, Date = date,
                StartsAt = SriLankaTime.ToUtc(date, new TimeOnly(13, 15)),
                EndsAt = SriLankaTime.ToUtc(date, new TimeOnly(16, 15)),
                HallId = first.HallId, LecturerId = lecturer.Id, BatchId = first.BatchId,
            });
            await db.SaveChangesAsync();
        });

        var after = await WorkloadOfAsync(s, lecturer);
        Assert.Equal(0m, Hours(after, s.FirstMonday));
        Assert.Equal(5m, Hours(after, s.FirstMonday.AddDays(14)));
        Assert.Equal(5m, after.GetProperty("busiestWeekHours").GetDecimal());
        Assert.Equal("OK", after.GetProperty("status").GetString());
    }

    [Theory]
    [InlineData(10, "NEAR")]
    [InlineData(11, "OVER")]
    public async Task Allocated_hours_decide_the_status_and_can_be_filtered(int hours, string status)
    {
        var s = await factory.CreateScenarioAsync();
        var lecturer = await NewLecturerAsync(maxHours: 10);
        await factory.WithDbAsync(async db =>
        {
            db.Add(new Allocation { OfferingId = s.It2101, LecturerId = lecturer.Id, WeeklyHours = hours });
            await db.SaveChangesAsync();
        });

        var workload = await WorkloadOfAsync(s, lecturer);
        Assert.Equal(status, workload.GetProperty("status").GetString());
        Assert.Equal(hours, workload.GetProperty("plannedWeeklyHours").GetInt32());

        var filtered = await GetAsync($"/api/v1/workload?semesterId={s.SemesterId}&status={status}");
        var only = Assert.Single(filtered.GetProperty("items").EnumerateArray());
        Assert.Equal(lecturer.Id, only.GetProperty("lecturerId").GetGuid());
    }

    [Fact]
    public async Task The_balance_report_groups_lecturers_by_department()
    {
        var s = await factory.CreateScenarioAsync();
        var lecturer = await NewLecturerAsync(maxHours: 10);
        await factory.WithDbAsync(async db =>
        {
            db.Add(new Allocation { OfferingId = s.It2101, LecturerId = lecturer.Id, WeeklyHours = 8 });
            await db.SaveChangesAsync();
        });

        var balance = await GetAsync(
            $"/api/v1/workload/balance?semesterId={s.SemesterId}&departmentId={SeedIds.For("department:IT")}");

        var it = Assert.Single(balance.EnumerateArray());
        Assert.Equal("IT", it.GetProperty("departmentCode").GetString());
        Assert.Equal(80, it.GetProperty("gapPercent").GetInt32()); // one at 80%, the others idle
        var lecturers = it.GetProperty("lecturers").EnumerateArray().ToList();
        Assert.Equal(lecturer.Id, lecturers[0].GetProperty("lecturerId").GetGuid());
        Assert.False(lecturers[0].GetProperty("canTakeMore").GetBoolean());
        Assert.Equal(lecturers.Count - 1, it.GetProperty("canTakeMoreCount").GetInt32());
    }

    [Fact]
    public async Task The_active_semester_is_the_default_and_students_are_refused()
    {
        var page = await GetAsync("/api/v1/workload");
        Assert.True(page.GetProperty("total").GetInt32() >= 8);

        var student = await factory.ClientAsync(
            PostgresApiFactory.StudentEmail, PostgresApiFactory.StudentPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/api/v1/workload")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync("/api/v1/workload/balance")).StatusCode);

        var admin = await factory.ClientAsync();
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.GetAsync($"/api/v1/workload?semesterId={Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task The_clash_check_warns_when_a_class_passes_the_weekly_limit()
    {
        var s = await factory.CreateScenarioAsync();
        var lecturer = await NewLecturerAsync(maxHours: 3);
        await AllocateAsync(s.It2101, lecturer.Id);
        await AllocateAsync(s.It2111, lecturer.Id);
        await CreateSessionAsync(s, lecturer.Id);

        var client = await factory.ClientAsync();
        var response = await client.PostAsJsonAsync(
            $"{Sessions}/validate", Body(s, lecturer.Id, day: "TUESDAY", offeringId: s.It2111));
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();

        var warnings = json.GetProperty("warnings").EnumerateArray()
            .Where(w => w.GetProperty("code").GetString() == "OVER_WEEKLY_HOURS").ToList();
        Assert.NotEmpty(warnings);
        Assert.Contains("would have 4 hours", warnings[0].GetProperty("message").GetString());
    }

    [Fact]
    public async Task Weekly_loads_cover_every_lecturer_and_week_asked_for()
    {
        var s = await factory.CreateScenarioAsync();
        var busy = await NewLecturerAsync(maxHours: 12);
        var idle = await NewLecturerAsync(maxHours: 6);
        await AllocateAsync(s.It2101, busy.Id);
        var sessionId = await CreateSessionAsync(s, busy.Id);

        Guid firstClass = default;
        await factory.WithDbAsync(async db => firstClass = await db.Occurrences
            .Where(o => o.SessionId == sessionId && o.Date == s.FirstMonday).Select(o => o.Id).SingleAsync());

        var weeks = new HashSet<DateOnly> { s.FirstMonday, s.FirstMonday.AddDays(14) };
        using var scope = factory.Services.CreateScope();
        var loads = await scope.ServiceProvider.GetRequiredService<IWorkloadReader>()
            .GetWeeklyLoadsAsync(new HashSet<Guid> { busy.Id, idle.Id }, weeks, new HashSet<Guid> { firstClass });

        Assert.Equal(4, loads.Count);
        TimeSpan Booked(Guid id, DateOnly week) => loads.Single(l => l.LecturerId == id && l.WeekStart == week).Booked;
        Assert.Equal(TimeSpan.Zero, Booked(busy.Id, s.FirstMonday)); // excluded
        Assert.Equal(TimeSpan.FromHours(2), Booked(busy.Id, s.FirstMonday.AddDays(14)));
        Assert.Equal(TimeSpan.Zero, Booked(idle.Id, s.FirstMonday));
        Assert.All(loads.Where(l => l.LecturerId == idle.Id), l => Assert.Equal(TimeSpan.FromHours(6), l.Maximum));
    }
}
