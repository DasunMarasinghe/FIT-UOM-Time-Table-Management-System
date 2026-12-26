using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Data.Seed;

namespace Timetable.Api.Tests.Audit;

/// <summary>The audit log: what is recorded, what is kept out of it, and who can read it.</summary>
public class AuditLogApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private const string Log = "/api/v1/audit-log";

    private static async Task<List<JsonElement>> EntriesAsync(HttpClient admin, string query) =>
        (await admin.GetFromJsonAsync<JsonElement>($"{Log}?pageSize=100&{query}")).GetProperty("items").EnumerateArray().ToList();

    private static async Task<JsonElement> Ok(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {text}");
        return text.Length == 0 ? default : JsonSerializer.Deserialize<JsonElement>(text);
    }

    private static (string? From, string? To) Change(JsonElement entry, string field)
    {
        var change = entry.GetProperty("changes").EnumerateArray().Single(c => c.GetProperty("field").GetString() == field);
        return (change.GetProperty("from").GetString(), change.GetProperty("to").GetString());
    }

    [Fact]
    public async Task Creating_changing_and_deleting_a_record_is_logged_with_names_and_values()
    {
        var admin = await factory.ClientAsync();
        var name = $"Audit Dept {Guid.NewGuid():N}"[..24];
        const string code = "AUDITDEPT";

        var id = (await Ok(await admin.PostAsJsonAsync("/api/v1/departments", new { code, name }))).GetProperty("id").GetGuid();
        await Ok(await admin.PutAsJsonAsync($"/api/v1/departments/{id}", new { code, name = $"{name} 2" }));
        await Ok(await admin.DeleteAsync($"/api/v1/departments/{id}"));

        var entries = await EntriesAsync(admin, $"entityType=DEPARTMENT&search={Uri.EscapeDataString(name)}");
        Assert.Equal(["DELETE", "UPDATE", "CREATE"], entries.Select(e => e.GetProperty("action").GetString()));
        Assert.All(entries, e => Assert.Equal("System Administrator", e.GetProperty("actorName").GetString()));
        Assert.Equal((name, $"{name} 2"), Change(entries[1], "Name"));
        Assert.Single(entries[1].GetProperty("changes").EnumerateArray());
        Assert.Equal(0, entries[0].GetProperty("changes").GetArrayLength());

        var onlyDeletes = await EntriesAsync(admin, $"action=DELETE&search={Uri.EscapeDataString(name)}");
        Assert.Single(onlyDeletes);
    }

    [Fact]
    public async Task Links_to_other_records_are_shown_by_name_and_generated_classes_are_left_out()
    {
        var s = await factory.CreateScenarioAsync();
        var admin = await factory.ClientAsync();
        await Ok(await admin.PostAsJsonAsync("/api/v1/sessions", new Dictionary<string, object?>
        {
            ["offeringId"] = s.It2101, ["lecturerId"] = s.LecturerA, ["hallId"] = s.Halls[0], ["dayOfWeek"] = "MONDAY",
            ["startTime"] = "08:15:00", ["endTime"] = "10:15:00", ["sessionType"] = "LECTURE", ["recurrence"] = "WEEKLY",
        }));

        var entry = (await EntriesAsync(admin, "entityType=SESSION"))[0];
        Assert.Equal("IN2101 for IT 2024 Batch, Monday 08:15", entry.GetProperty("entityName").GetString());
        Assert.Contains("Nadeesha Perera", Change(entry, "LecturerId").To);
        Assert.StartsWith("Test Hall", Change(entry, "HallId").To);

        // One entry for the session, none for its dated classes.
        await factory.WithDbAsync(async db =>
            Assert.DoesNotContain("OCCURRENCE", await db.AuditEntries.Select(a => a.EntityType).Distinct().ToListAsync()));
    }

    [Fact]
    public async Task Passwords_and_phone_numbers_are_never_written_to_the_log()
    {
        var admin = await factory.ClientAsync();
        var email = $"audit-{Guid.NewGuid():N}@test.local";
        const string password = "Secret12345";
        await Ok(await admin.PostAsJsonAsync("/api/v1/users", new
        {
            email, fullName = "Audited Student", password, roles = new[] { "Student" }, batchId = SeedIds.For("batch:IT:2024"),
        }));
        var student = await factory.ClientAsync(email, password);
        await Ok(await student.PutAsJsonAsync("/api/v1/me/profile", new { fullName = "Audited Student", phoneNumber = "0711234567" }));

        var created = (await EntriesAsync(admin, $"entityType=USER_ACCOUNT&action=CREATE&search={email}")).Single();
        Assert.Equal((null, "(hidden)"), Change(created, "PasswordHash"));
        Assert.Equal((null, "IT 2024 Batch"), Change(created, "BatchId"));
        var phone = (await EntriesAsync(admin, $"action=UPDATE&search={email}")).Single();
        Assert.Equal("Audited Student", phone.GetProperty("actorName").GetString());
        Assert.Equal((null, "(hidden)"), Change(phone, "PhoneNumber"));

        await factory.WithDbAsync(async db =>
        {
            var hash = (await db.Users.SingleAsync(u => u.Email == email)).PasswordHash!;
            Assert.False(await db.AuditEntries.AnyAsync(a => a.Changes.Contains(hash) || a.Changes.Contains("0711234567")));
        });
    }

    [Fact]
    public async Task Dates_are_Sri_Lanka_dates_and_both_ends_count()
    {
        var admin = await factory.ClientAsync();
        await Ok(await admin.PostAsJsonAsync("/api/v1/equipment", new { name = $"Audit Item {Guid.NewGuid():N}" }));
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5.5));

        Assert.NotEmpty(await EntriesAsync(admin, $"from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}"));
        Assert.Empty(await EntriesAsync(admin, $"from={today.AddDays(2):yyyy-MM-dd}"));
        Assert.Empty(await EntriesAsync(admin, $"to={today.AddDays(-2):yyyy-MM-dd}"));
    }

    [Fact]
    public async Task Only_admins_can_read_it_and_seeding_is_not_in_it()
    {
        var coordinator = await factory.ClientAsync(PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await coordinator.GetAsync(Log)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(Log)).StatusCode);

        await factory.WithDbAsync(async db =>
            Assert.False(await db.AuditEntries.AnyAsync(a => a.EntityType == "SUBJECT")));
    }
}
