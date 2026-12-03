using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Timetable.Api.Data;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Tests.Timetable;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Tests.Halls;

/// <summary>Best-fit hall suggestions (Member 4). Needs PostgreSQL in Docker.</summary>
public class HallSuggestionsApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private const string Url = "/api/v1/halls/suggestions";

    /// <summary>
    /// Halls of this test's own, picked out from all others by a piece of equipment only they have.
    /// </summary>
    private async Task<(Equipment Tag, List<Hall> Halls)> HallsAsync(params int[] capacities)
    {
        var id = Guid.NewGuid().ToString()[..8];
        var tag = new Equipment { Name = $"Tag {id}" };
        var building = new Building { Name = $"Building {id}" };
        var halls = capacities.Select(c => new Hall
        {
            Name = $"Hall {id}-{c}", Capacity = c, HallType = HallType.LectureHall, Building = building,
            Equipment = [new HallEquipment { Equipment = tag, Quantity = 1 }],
        }).ToList();

        await factory.WithDbAsync(async db =>
        {
            db.AddRange(halls);
            await db.SaveChangesAsync();
        });

        return (tag, halls);
    }

    private static string Query(Equipment tag, DateOnly date, string extra, string start = "08:15", string end = "10:15") =>
        $"{Url}?date={date:yyyy-MM-dd}&start={start}&end={end}&equipment={tag.Id}{extra}";

    private async Task<List<JsonElement>> SuggestAsync(string url)
    {
        var client = await factory.ClientAsync(
            PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);
        var response = await client.GetAsync(url);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == HttpStatusCode.OK, json.ToString());
        return json.EnumerateArray().ToList();
    }

    private static List<int> Capacities(List<JsonElement> halls) =>
        halls.Select(h => h.GetProperty("capacity").GetInt32()).ToList();

    [Fact]
    public async Task Halls_that_fit_the_batch_come_smallest_first()
    {
        var s = await factory.CreateScenarioAsync();
        var (tag, _) = await HallsAsync(200, 60, 120, 150);

        // IT 2024 has 110 students.
        var list = await SuggestAsync(Query(tag, s.FirstMonday, $"&batchId={s.ItBatch2024}"));

        Assert.Equal([120, 150, 200], Capacities(list));
        Assert.Equal(10, list[0].GetProperty("spareSeats").GetInt32());
        Assert.Equal("LECTURE_HALL", list[0].GetProperty("hallType").GetString());

        // A number of students overrides the batch size, for example for a lab group.
        Assert.Equal([60, 120, 150, 200],
            Capacities(await SuggestAsync(Query(tag, s.FirstMonday, $"&batchId={s.ItBatch2024}&students=55"))));
    }

    [Fact]
    public async Task Booked_and_closed_halls_are_not_offered()
    {
        var s = await factory.CreateScenarioAsync();
        var (tag, halls) = await HallsAsync(120, 150, 200);

        var admin = await factory.ClientAsync();
        var created = await admin.PostAsJsonAsync("/api/v1/sessions", new
        {
            offeringId = s.It2101, lecturerId = s.LecturerA, hallId = halls[0].Id, dayOfWeek = "MONDAY",
            startTime = "08:15:00", endTime = "10:15:00", sessionType = "LECTURE", recurrence = "WEEKLY",
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        await factory.WithDbAsync(async db =>
        {
            db.Add(new HallMaintenance
            {
                HallId = halls[1].Id, Reason = "Repairs",
                StartsAt = SriLankaTime.ToUtc(s.FirstMonday, new TimeOnly(7, 0)),
                EndsAt = SriLankaTime.ToUtc(s.FirstMonday, new TimeOnly(18, 0)),
            });
            await db.SaveChangesAsync();
        });

        var list = await SuggestAsync(Query(tag, s.FirstMonday, "&students=100"));

        Assert.Equal([200], Capacities(list));
    }

    [Fact]
    public async Task Bad_requests_are_refused_and_students_cannot_ask()
    {
        var (tag, _) = await HallsAsync(100);
        var date = new DateOnly(2027, 1, 11);
        var admin = await factory.ClientAsync();

        foreach (var url in new[]
                 {
                     Query(tag, date, ""),                                   // no batch or students
                     Query(tag, date, "&students=50", "10:15", "08:15"),     // backwards
                     $"{Url}?students=50",                                   // no date or times
                     Query(tag, date, $"&batchId={Guid.NewGuid()}"),         // unknown batch
                     Query(tag, date, $"&students=50&equipment={Guid.NewGuid()}"),
                 })
        {
            var response = await admin.GetAsync(url);
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{url}: {response.StatusCode}");
        }

        var student = await factory.ClientAsync(
            PostgresApiFactory.StudentEmail, PostgresApiFactory.StudentPassword);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await student.GetAsync(Query(tag, date, "&students=50"))).StatusCode);
    }
}
