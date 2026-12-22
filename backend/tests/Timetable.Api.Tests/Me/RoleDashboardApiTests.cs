using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Contracts.Auth;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Exams;
using Timetable.Api.Domain.Halls;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Tests.Infrastructure;
using Timetable.Domain.Timetable;

namespace Timetable.Api.Tests.Me;

/// <summary>The administrator and hall manager dashboards against real PostgreSQL.</summary>
public class RoleDashboardApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    private const string Password = "TestUser123";

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private async Task<(string Id, string Email)> UserAsync(string role)
    {
        var email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@test.local";
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser { UserName = email, Email = email, FullName = $"Test {role}" };
        Assert.True((await users.CreateAsync(user, Password)).Succeeded);
        await users.AddToRoleAsync(user, role);
        return (user.Id, email);
    }

    private static async Task<HttpClient> SignInAsync(WebApplicationFactory<Program> app, string email, string password = Password)
    {
        var client = app.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        var auth = await login.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
        return client;
    }

    private static async Task<JsonElement> Ok(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{response.StatusCode}: {body}");
        return body;
    }

    [Fact]
    public async Task The_admin_dashboard_shows_totals_and_the_active_semester_and_is_for_admins_only()
    {
        var s = await factory.CreateScenarioAsync();
        await factory.WithDbAsync(async db =>
        {
            await db.Semesters.Where(x => x.Status == SemesterStatus.Active)
                .ExecuteUpdateAsync(x => x.SetProperty(y => y.Status, SemesterStatus.Closed));
            await db.Semesters.Where(x => x.Id == s.SemesterId)
                .ExecuteUpdateAsync(x => x.SetProperty(y => y.Status, SemesterStatus.Active));
        });
        var hallId = s.NextHall();
        await factory.WithDbAsync(async db =>
        {
            db.HallMaintenance.Add(new HallMaintenance
            {
                HallId = hallId, Reason = "Painting",
                StartsAt = DateTimeOffset.UtcNow.AddHours(-1), EndsAt = DateTimeOffset.UtcNow.AddDays(1),
            });
            await db.SaveChangesAsync();
        });

        var admin = await factory.ClientAsync();
        var dashboard = await Ok(await admin.GetAsync("/api/v1/dashboard/admin"));

        await factory.WithDbAsync(async db =>
        {
            Assert.Equal(await db.Users.CountAsync(), dashboard.GetProperty("userAccounts").GetInt32());
            Assert.Equal(await db.Subjects.CountAsync(), dashboard.GetProperty("subjects").GetInt32());
            Assert.Equal(await db.Halls.CountAsync(), dashboard.GetProperty("halls").GetInt32());
            Assert.Equal(await db.Roles.CountAsync(), dashboard.GetProperty("roles").GetInt32());
            Assert.Equal(dashboard.GetProperty("halls").GetInt32() - 1, dashboard.GetProperty("availableHalls").GetInt32());
        });
        Assert.Equal(1, dashboard.GetProperty("hallsUnderMaintenance").GetInt32());
        Assert.Equal($"{s.FirstMonday.Year}/{s.FirstMonday.Year + 1} Semester 1",
            dashboard.GetProperty("activeSemester").GetProperty("name").GetString());

        var coordinator = await factory.ClientAsync(PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await coordinator.GetAsync("/api/v1/dashboard/admin")).StatusCode);
    }

    [Fact]
    public async Task The_hall_dashboard_shows_the_managers_halls_status_equipment_bookings_and_displaced_classes()
    {
        var s = await factory.CreateScenarioAsync();
        var openHall = s.NextHall();
        var closedHall = s.NextHall();
        var (managerId, managerEmail) = await UserAsync(Roles.HallManager);
        var (_, strangerEmail) = await UserAsync(Roles.HallManager);

        var coordinator = await factory.ClientAsync(PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);
        foreach (var (hall, start, end) in new[] { (openHall, "08:15:00", "10:15:00"), (closedHall, "10:30:00", "12:30:00") })
        {
            (await coordinator.PostAsJsonAsync("/api/v1/sessions", new Dictionary<string, object?>
            {
                ["offeringId"] = s.It2101, ["lecturerId"] = s.LecturerA, ["hallId"] = hall,
                ["dayOfWeek"] = "MONDAY", ["startTime"] = start, ["endTime"] = end,
                ["sessionType"] = "LECTURE", ["recurrence"] = "WEEKLY",
            })).EnsureSuccessStatusCode();
        }

        await factory.WithDbAsync(async db =>
        {
            await db.Semesters.Where(x => x.Status == SemesterStatus.Active)
                .ExecuteUpdateAsync(x => x.SetProperty(y => y.Status, SemesterStatus.Closed));
            await db.Semesters.Where(x => x.Id == s.SemesterId)
                .ExecuteUpdateAsync(x => x.SetProperty(y => y.Status, SemesterStatus.Active));

            (await db.Halls.Where(h => h.Id == openHall).Select(h => h.Building).SingleAsync()).ManagerId = managerId;
            var projector = new Equipment { Name = $"Projector {Guid.NewGuid():N}" };
            db.HallEquipment.AddRange(
                new HallEquipment { HallId = openHall, Equipment = projector, Condition = EquipmentCondition.Working },
                new HallEquipment { HallId = openHall, Equipment = new Equipment { Name = "Broken mic" }, Condition = EquipmentCondition.OutOfOrder });
            // Closed on the first Monday only.
            db.HallMaintenance.Add(new HallMaintenance
            {
                HallId = closedHall, Reason = "Roof repairs",
                StartsAt = SriLankaTime.ToUtc(s.FirstMonday, new TimeOnly(0, 0)),
                EndsAt = SriLankaTime.ToUtc(s.FirstMonday.AddDays(1), new TimeOnly(0, 0)),
            });
            await db.SaveChangesAsync();
        });

        // "Now" is the first Monday, 07:00.
        await using var app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(new FixedClock(SriLankaTime.ToUtc(s.FirstMonday, new TimeOnly(7, 0))))));

        var dashboard = await Ok(await (await SignInAsync(app, managerEmail)).GetAsync("/api/v1/dashboard/hall"));

        Assert.Equal(8, dashboard.GetProperty("managedHalls").GetInt32()); // every hall of the scenario's building
        Assert.Equal(7, dashboard.GetProperty("availableHalls").GetInt32());
        Assert.Equal(1, dashboard.GetProperty("underMaintenance").GetInt32());
        Assert.Equal(2, dashboard.GetProperty("todaysBookings").GetInt32());

        var halls = dashboard.GetProperty("halls").EnumerateArray().ToList();
        var open = halls.Single(h => h.GetProperty("hallId").GetGuid() == openHall);
        Assert.Equal("AVAILABLE", open.GetProperty("status").GetString());
        var equipment = open.GetProperty("equipment").EnumerateArray().Select(e => e.GetString()!).ToList();
        Assert.Single(equipment);
        Assert.StartsWith("Projector", equipment[0]);
        var closed = halls.Single(h => h.GetProperty("hallId").GetGuid() == closedHall);
        Assert.Equal("MAINTENANCE", closed.GetProperty("status").GetString());

        var displaced = Assert.Single(dashboard.GetProperty("displacedSessions").EnumerateArray().ToList());
        Assert.Equal("Roof repairs", displaced.GetProperty("reason").GetString());
        Assert.Equal(1, displaced.GetProperty("classesAffected").GetInt32());

        // Another hall manager sees none of these halls; a coordinator may not open it at all.
        var stranger = await Ok(await (await SignInAsync(app, strangerEmail)).GetAsync("/api/v1/dashboard/hall"));
        Assert.Equal(0, stranger.GetProperty("managedHalls").GetInt32());
        var admin = await SignInAsync(app, ApiFactory.AdminEmail, ApiFactory.AdminPassword);
        Assert.True((await Ok(await admin.GetAsync("/api/v1/dashboard/hall"))).GetProperty("managedHalls").GetInt32() >= 8);
        var coordinatorClient = await SignInAsync(app, PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await coordinatorClient.GetAsync("/api/v1/dashboard/hall")).StatusCode);
    }

    [Fact]
    public async Task The_hall_dashboard_lists_upcoming_exams_with_only_the_rooms_in_the_managers_halls()
    {
        var s = await factory.CreateScenarioAsync();
        var mine = s.NextHall();
        var mineToo = s.NextHall();
        var (managerId, managerEmail) = await UserAsync(Roles.HallManager);
        var (otherManagerId, otherEmail) = await UserAsync(Roles.HallManager);

        var now = SriLankaTime.ToUtc(s.FirstMonday, new TimeOnly(7, 0));
        var tuesday = s.FirstMonday.AddDays(1);

        Guid otherHall = Guid.Empty;
        Guid ended = Guid.Empty;
        Guid cancelled = Guid.Empty;

        await factory.WithDbAsync(async db =>
        {
            // The scenario's halls share one building: make this manager its manager, and put
            // a hall in a building of their own for the other manager.
            (await db.Halls.Where(h => h.Id == mine).Select(h => h.Building).SingleAsync()).ManagerId = managerId;
            var building = new Building { Name = $"Other {Guid.NewGuid():N}", ManagerId = otherManagerId };
            var hall = new Hall { Name = $"Other hall {Guid.NewGuid():N}", Building = building, Capacity = 100 };
            db.Halls.Add(hall);
            await db.SaveChangesAsync();
            otherHall = hall.Id;

            ExamBooking Exam(DateOnly date, TimeOnly start, ExamBookingStatus status = ExamBookingStatus.Scheduled,
                params (Guid HallId, string First, string Last, int Students)[] rooms)
            {
                var exam = new ExamBooking
                {
                    OfferingId = s.It2101,
                    StartsAt = SriLankaTime.ToUtc(date, start),
                    EndsAt = SriLankaTime.ToUtc(date, start.AddMinutes(90)),
                    DurationMinutes = 90,
                    VenueType = HallType.ComputerLab,
                    Status = status,
                    RequestedByUserId = managerId,
                    Rooms = rooms.Select(r => new ExamRoom
                    {
                        HallId = r.HallId, FirstIndex = r.First, LastIndex = r.Last,
                        StudentCount = r.Students, Capacity = 200,
                    }).ToList(),
                };
                db.ExamBookings.Add(exam);
                return exam;
            }

            // One exam over two of the manager's halls and the other manager's hall.
            Exam(tuesday, new TimeOnly(10, 0), ExamBookingStatus.Scheduled,
                (mine, "244001A", "244060K", 60), (mineToo, "244061L", "244120D", 60),
                (otherHall, "244121E", "244150H", 30));
            // Held entirely in the other manager's hall, one that already ended, and one cancelled.
            Exam(tuesday, new TimeOnly(13, 0), ExamBookingStatus.Scheduled, (otherHall, "244001A", "244010J", 10));
            ended = Exam(s.FirstMonday, new TimeOnly(5, 0), ExamBookingStatus.Scheduled, (mine, "244001A", "244010J", 10)).Id;
            cancelled = Exam(tuesday.AddDays(1), new TimeOnly(10, 0), ExamBookingStatus.Cancelled, (mine, "244001A", "244010J", 10)).Id;
            await db.SaveChangesAsync();
        });

        // "Now" is the first Monday, 07:00: the 05:00 exam that day is over.
        await using var app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(new FixedClock(now))));

        var dashboard = await Ok(await (await SignInAsync(app, managerEmail)).GetAsync("/api/v1/dashboard/hall"));

        var exam = Assert.Single(dashboard.GetProperty("upcomingExams").EnumerateArray().ToList());
        Assert.Equal(tuesday, DateOnly.FromDateTime(SriLankaTime.ToLocal(exam.GetProperty("startsAt").GetDateTimeOffset())));
        var rooms = exam.GetProperty("rooms").EnumerateArray().ToList();
        Assert.Equal(2, rooms.Count); // the other building's room is not shown
        Assert.DoesNotContain(rooms, r => r.GetProperty("hallId").GetGuid() == otherHall);
        Assert.Equal(["244001A", "244061L"], rooms.Select(r => r.GetProperty("firstIndex").GetString()).Order());
        Assert.Equal(120, rooms.Sum(r => r.GetProperty("studentCount").GetInt32()));
        Assert.NotEqual(ended, exam.GetProperty("examId").GetGuid());
        Assert.NotEqual(cancelled, exam.GetProperty("examId").GetGuid());

        // The other manager sees their own two exams, each with only their hall.
        var other = await Ok(await (await SignInAsync(app, otherEmail)).GetAsync("/api/v1/dashboard/hall"));
        var otherExams = other.GetProperty("upcomingExams").EnumerateArray().ToList();
        Assert.Equal(2, otherExams.Count);
        Assert.All(otherExams, e =>
            Assert.Equal(otherHall, Assert.Single(e.GetProperty("rooms").EnumerateArray().ToList()).GetProperty("hallId").GetGuid()));
        Assert.True(otherExams[0].GetProperty("startsAt").GetDateTimeOffset() <= otherExams[1].GetProperty("startsAt").GetDateTimeOffset());
    }
}
