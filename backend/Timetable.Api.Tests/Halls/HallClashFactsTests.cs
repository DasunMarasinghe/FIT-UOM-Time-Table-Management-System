using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Tests.Timetable;
using Timetable.Application.Halls;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Tests.Halls;

/// <summary>
/// The clash checker sees the real halls and lecturer availability (Member 4).
/// Needs Docker Desktop running.
/// </summary>
public class HallClashFactsTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private const string Sessions = "/api/v1/sessions";

    // ---------- helpers ----------

    /// <summary>A weekly Monday lecture, 08:15–10:15, for IN2101 / IT 2024 (100 students expected).</summary>
    private static Dictionary<string, object?> Body(
        Scenario s, Guid hallId, Guid? offeringId = null, Guid? lecturerId = null) => new()
    {
        ["offeringId"] = offeringId ?? s.It2101,
        ["lecturerId"] = lecturerId ?? s.LecturerA,
        ["hallId"] = hallId,
        ["dayOfWeek"] = "MONDAY",
        ["startTime"] = "08:15:00",
        ["endTime"] = "10:15:00",
        ["sessionType"] = "LECTURE",
        ["recurrence"] = "WEEKLY",
        ["isOnline"] = false,
        ["groupNumber"] = null,
    };

    private async Task<(Guid Id, string Name)> AddHallAsync(int capacity = 200, Action<Hall>? configure = null)
    {
        var tag = Guid.NewGuid().ToString()[..8];
        var hall = new Hall
        {
            Name = $"Test Hall {tag}",
            Capacity = capacity,
            HallType = HallType.LectureHall,
            Building = new Building { Name = $"Test Building {tag}" },
        };
        configure?.Invoke(hall);

        await factory.WithDbAsync(async db =>
        {
            db.Halls.Add(hall);
            await db.SaveChangesAsync();
        });

        return (hall.Id, hall.Name);
    }

    private async Task<List<(string Code, string Message, string Date)>> WarningsAsync(object body)
    {
        var client = await factory.ClientAsync();
        var response = await client.PostAsJsonAsync($"{Sessions}/validate", body);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == HttpStatusCode.OK, json.ToString());

        return json.GetProperty("warnings").EnumerateArray()
            .Select(w => (
                w.GetProperty("code").GetString()!,
                w.GetProperty("message").GetString()!,
                w.GetProperty("date").GetString()!))
            .ToList();
    }

    private static DateTimeOffset At(DateOnly date, int hour) => SriLankaTime.ToUtc(date, new TimeOnly(hour, 0));

    // ---------- through the clash check ----------

    [Fact]
    public async Task A_big_open_hall_gives_no_warnings()
    {
        var s = await factory.CreateScenarioAsync();
        var hall = await AddHallAsync(capacity: 200);

        Assert.Empty(await WarningsAsync(Body(s, hall.Id)));
    }

    [Fact]
    public async Task A_hall_smaller_than_the_batch_is_warned_about_by_name()
    {
        var s = await factory.CreateScenarioAsync();
        var hall = await AddHallAsync(capacity: 60);

        var warnings = await WarningsAsync(Body(s, hall.Id));

        Assert.All(warnings, w => Assert.Equal("HALL_TOO_SMALL", w.Code));
        Assert.StartsWith($"{hall.Name} seats 60, but 100 students", warnings[0].Message);
    }

    [Fact]
    public async Task Maintenance_is_warned_about_only_on_the_dates_it_covers()
    {
        var s = await factory.CreateScenarioAsync();
        var hall = await AddHallAsync(configure: h => h.Maintenance.Add(new HallMaintenance
        {
            StartsAt = At(s.FirstMonday, 7),
            EndsAt = At(s.FirstMonday, 18),
            Reason = "Rewiring",
        }));

        var warning = Assert.Single(await WarningsAsync(Body(s, hall.Id)));

        Assert.Equal("MAINTENANCE", warning.Code);
        Assert.Equal(s.FirstMonday.ToString("yyyy-MM-dd"), warning.Date);
        Assert.Contains("Rewiring", warning.Message);
    }

    [Fact]
    public async Task A_class_outside_the_opening_hours_is_warned_about()
    {
        var s = await factory.CreateScenarioAsync();
        var hall = await AddHallAsync(configure: h => h.Availability.Add(new HallAvailability
        {
            DayOfWeek = DayOfWeek.Monday,
            StartTime = new TimeOnly(13, 0),
            EndTime = new TimeOnly(18, 0),
        }));

        var warnings = await WarningsAsync(Body(s, hall.Id));

        Assert.NotEmpty(warnings);
        Assert.All(warnings, w => Assert.Equal("HALL_CLOSED", w.Code));
    }

    [Fact]
    public async Task An_unavailable_lecturer_is_warned_about()
    {
        var s = await factory.CreateScenarioAsync();
        var hall = await AddHallAsync();
        // A lecturer of this test's own, so other tests are not affected.
        var lecturer = new Lecturer
        {
            FullName = $"Away {Guid.NewGuid().ToString()[..8]}",
            Title = "Dr.",
            DepartmentId = SeedIds.For("department:IT"),
            MaxWeeklyHours = 20,
        };

        await factory.WithDbAsync(async db =>
        {
            db.Lecturers.Add(lecturer);
            db.LecturerAvailability.Add(new LecturerAvailability
            {
                LecturerId = lecturer.Id,
                DayOfWeek = DayOfWeek.Monday,
                StartTime = new TimeOnly(8, 0),
                EndTime = new TimeOnly(9, 0),
                Available = false,
            });
            await db.SaveChangesAsync();
        });

        var warnings = await WarningsAsync(Body(s, hall.Id, lecturerId: lecturer.Id));

        Assert.NotEmpty(warnings);
        Assert.All(warnings, w => Assert.Equal("LECTURER_UNAVAILABLE", w.Code));
        Assert.StartsWith($"Dr. {lecturer.FullName} is marked unavailable", warnings[0].Message);
    }

    [Fact]
    public async Task A_hall_clash_names_the_real_hall()
    {
        var s = await factory.CreateScenarioAsync();
        var hall = await AddHallAsync();
        var client = await factory.ClientAsync();
        var first = await client.PostAsJsonAsync(Sessions, Body(s, hall.Id));
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var response = await client.PostAsJsonAsync(
            Sessions, Body(s, hall.Id, offeringId: s.Itm2101, lecturerId: s.LecturerB));

        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.StartsWith($"{hall.Name} is booked for IN2101", problem.GetProperty("detail").GetString());
    }

    // ---------- the facts themselves ----------

    [Fact]
    public async Task Facts_hold_only_working_equipment_and_current_records()
    {
        var day = new DateOnly(2033, 5, 2);
        var working = new Equipment { Name = $"Working {Guid.NewGuid()}" };
        var broken = new Equipment { Name = $"Broken {Guid.NewGuid()}" };

        var hall = await AddHallAsync(capacity: 80, configure: h =>
        {
            h.Equipment.Add(new HallEquipment { Equipment = working, Quantity = 1 });
            h.Equipment.Add(new HallEquipment
                { Equipment = broken, Quantity = 1, Condition = EquipmentCondition.OutOfOrder });
            h.Maintenance.Add(new HallMaintenance
                { StartsAt = At(day, 9), EndsAt = At(day, 11), Reason = "Inside the window" });
            h.Maintenance.Add(new HallMaintenance
                { StartsAt = At(day.AddDays(30), 9), EndsAt = At(day.AddDays(30), 11), Reason = "Later" });
            h.Availability.Add(new HallAvailability
                { DayOfWeek = DayOfWeek.Monday, StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(18, 0) });
            h.Availability.Add(new HallAvailability
                { DayOfWeek = DayOfWeek.Tuesday, StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(18, 0) });
        });

        // A removed (soft-deleted) window must not come back.
        await factory.WithDbAsync(async db =>
        {
            var tuesday = db.HallAvailability.Single(a => a.HallId == hall.Id && a.DayOfWeek == DayOfWeek.Tuesday);
            db.HallAvailability.Remove(tuesday);
            await db.SaveChangesAsync();
        });

        var unknown = Guid.NewGuid();
        using var scope = factory.Services.CreateScope();
        var facts = await scope.ServiceProvider.GetRequiredService<IResourceFacts>().GetAsync(
            new HashSet<Guid> { hall.Id, unknown },
            new HashSet<Guid> { SeedIds.For("lecturer:Nadeesha Perera") },
            At(day, 8),
            At(day, 18));

        var real = facts.Halls[hall.Id];
        Assert.Equal(hall.Name, real.Name);
        Assert.Equal(80, real.Capacity);
        Assert.Equal(working.Id, Assert.Single(real.EquipmentIds));
        Assert.Equal("Inside the window", Assert.Single(real.Maintenance).Reason);
        Assert.Equal(DayOfWeek.Monday, Assert.Single(real.Availability).Day);

        // An id with no hall record gets a stand-in with no limits.
        Assert.Equal(int.MaxValue, facts.Halls[unknown].Capacity);
        Assert.StartsWith("Hall ", facts.Halls[unknown].Name);

        Assert.Equal("Dr. Nadeesha Perera", Assert.Single(facts.Lecturers.Values).Name);
    }
}
