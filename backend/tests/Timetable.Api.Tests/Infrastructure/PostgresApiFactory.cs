using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;
using Timetable.Api.Contracts.Auth;
using Timetable.Api.Data;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Tests.Infrastructure;

/// <summary>
/// Runs the real API against a throwaway PostgreSQL 17 in Docker, with all migrations
/// applied. The timetable needs real PostgreSQL: SQLite cannot compare these time columns
/// or run the exclusion constraints that block clashes. Docker Desktop must be running.
/// </summary>
public class PostgresApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string StudentEmail = "student@test.local";
    public const string StudentPassword = "TestStudent123";
    public const string CoordinatorEmail = "coordinator@test.local";
    public const string CoordinatorPassword = "TestCoordinator123";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17")
        .Build();

    private int _nextYear = 2040;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.UseSetting("ConnectionStrings:DefaultConnection", _postgres.GetConnectionString());
        builder.UseSetting("Jwt:Key", ApiFactory.JwtKey);
        builder.UseSetting("Jwt:Issuer", ApiFactory.Issuer);
        builder.UseSetting("Jwt:Audience", ApiFactory.Audience);
        builder.UseSetting("Jwt:ExpiryMinutes", "60");
        builder.UseSetting("Seed:AdminEmail", ApiFactory.AdminEmail);
        builder.UseSetting("Seed:AdminPassword", ApiFactory.AdminPassword);
        // Tests sign in many times from one address; RateLimitTests checks the limit itself.
        // Test accounts use @test.local; UsersApiTests checks the @uom.lk rule.
        builder.UseSetting("Accounts:EmailDomain", "");
        builder.UseSetting("RateLimiting:LoginsPerMinute", "10000");
        builder.UseSetting("Reminders:WorkerEnabled", "false");
    }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        using (var scope = Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
            await scope.ServiceProvider.GetRequiredService<AcademicSeeder>().SeedAsync();
        }

        await DbSeeder.SeedAsync(Services);

        using (var scope = Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<HallsSeeder>().SeedAsync();
        }

        using (var scope = Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var student = new ApplicationUser { UserName = StudentEmail, Email = StudentEmail, FullName = "Test Student" };
            await users.CreateAsync(student, StudentPassword);
            await users.AddToRoleAsync(student, Roles.Student);

            var coordinator = new ApplicationUser
            { UserName = CoordinatorEmail, Email = CoordinatorEmail, FullName = "Test Coordinator" };
            await users.CreateAsync(coordinator, CoordinatorPassword);
            await users.AddToRoleAsync(coordinator, Roles.Coordinator);
        }
    }

    public async Task<HttpClient> ClientAsync(string? email = ApiFactory.AdminEmail, string? password = ApiFactory.AdminPassword)
    {
        var client = CreateClient();
        if (email is null) return client;

        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
        return client;
    }

    /// <summary>
    /// A private semester for one test, in its own far-future year so tests never clash with
    /// each other and results don't depend on today's date. It runs 10 weeks from a Monday,
    /// with a holiday on its second Monday and a break in week 6.
    /// </summary>
    /// <param name="allocate">False for tests that create allocations themselves.</param>
    public async Task<Scenario> CreateScenarioAsync(bool allocate = true)
    {
        var year = Interlocked.Increment(ref _nextYear);
        var start = new DateOnly(year, 3, 1);
        while (start.DayOfWeek != DayOfWeek.Monday) start = start.AddDays(1);

        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var semester = new Semester
        {
            AcademicYear = $"{year}/{year + 1}",
            Number = 1,
            StartDate = start,
            EndDate = start.AddDays(7 * 10 - 3), // Friday of week 10
            Status = SemesterStatus.Draft,
        };
        var holiday = new AcademicCalendarEvent
        {
            Semester = semester, Name = "Poya", Type = CalendarEventType.Holiday,
            StartsOn = start.AddDays(7), EndsOn = start.AddDays(7),
        };
        var breakWeek = new AcademicCalendarEvent
        {
            Semester = semester, Name = "Mid semester break", Type = CalendarEventType.StudyWeek,
            StartsOn = start.AddDays(35), EndsOn = start.AddDays(39),
        };

        Offering Offer(string subject, string batch) => new()
        {
            Semester = semester,
            SubjectId = SeedIds.For($"subject:{subject}"),
            BatchId = SeedIds.For($"batch:{batch}"),
            ExpectedStudents = 100,
        };

        var it2101 = Offer("IN2101", "IT:2024");
        var it2111 = Offer("IN2111", "IT:2024");
        var itm2101 = Offer("IN2101", "ITM:2024");

        // Sessions need an allocated lecturer: Dr. Perera teaches every offering here, and
        // Dr. Wijesinghe and Mr. Silva assist. Ms. Herath is left unallocated on purpose.
        var allocations =
            from offering in new[] { it2101, it2111, itm2101 }
            from lecturer in new[] { ("Nadeesha Perera", AllocationRole.Main),
                                     ("Kasun Wijesinghe", AllocationRole.Assistant),
                                     ("Tharindu Silva", AllocationRole.Assistant) }
            select new Allocation
            {
                Offering = offering,
                LecturerId = SeedIds.For($"lecturer:{lecturer.Item1}"),
                WeeklyHours = 2,
                Role = lecturer.Item2,
            };

        // Big halls with no opening-hours limits, so tests see no hall warnings unless they add some.
        var building = new Building { Name = $"Test Building {year}" };
        var halls = Enumerable.Range(1, 8)
            .Select(n => new Hall
            {
                Name = $"Test Hall {year}-{n}", Capacity = 200,
                HallType = HallType.LectureHall, Building = building,
            })
            .ToList();

        db.AddRange(semester, holiday, breakWeek, it2101, it2111, itm2101);
        if (allocate) db.AddRange(allocations);
        db.AddRange(halls);
        await db.SaveChangesAsync();

        return new Scenario(
            semester.Id, start, it2101.Id, it2111.Id, itm2101.Id,
            SeedIds.For("batch:IT:2024"),
            SeedIds.For("lecturer:Nadeesha Perera"),
            SeedIds.For("lecturer:Kasun Wijesinghe"))
        {
            Halls = halls.Select(h => h.Id).ToList()
        };
    }

    public async Task WithDbAsync(Func<ApplicationDbContext, Task> action)
    {
        using var scope = Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}

/// <summary>Ids for one test's private semester. Weeks: 10, minus the break = 9 teaching weeks.</summary>
public record Scenario(
    Guid SemesterId,
    DateOnly FirstMonday,
    Guid It2101,
    Guid It2111,
    Guid Itm2101,
    Guid ItBatch2024,
    Guid LecturerA,
    Guid LecturerB)
{
    /// <summary>Eight 200-seat test halls of this scenario.</summary>
    public IReadOnlyList<Guid> Halls { get; init; } = [];

    /// <summary>Allocated as an assistant to every offering of the scenario.</summary>
    public Guid LecturerC { get; } = SeedIds.For("lecturer:Tharindu Silva");

    /// <summary>Not allocated to any offering of the scenario.</summary>
    public Guid Unallocated { get; } = SeedIds.For("lecturer:Dilini Herath");

    private int _nextHall;

    /// <summary>A different test hall on each call, so tests do not clash by accident.</summary>
    public Guid NextHall() => Halls[Interlocked.Increment(ref _nextHall) % Halls.Count];
}
