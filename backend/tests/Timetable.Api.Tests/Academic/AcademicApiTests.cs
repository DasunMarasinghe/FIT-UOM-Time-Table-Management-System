using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Data;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Academic;
using Timetable.Api.Domain.Identity;
using static Timetable.Api.Tests.Academic.AcademicTestHelpers;

namespace Timetable.Api.Tests.Academic;

/// <summary>
/// Academic data (Member 2): CRUD with roles, integrity rules, semester status rules and teaching weeks.
/// Runs on in-memory SQLite (no Docker needed); search and DUPLICATE errors are covered by
/// <see cref="AcademicPostgresApiTests"/>.
/// </summary>
public class AcademicApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string StudentEmail = "academic-student@test.local";
    private const string StudentPassword = "Student123";

    public async Task InitializeAsync()
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AcademicSeeder>().SeedAsync();

        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        if (await users.FindByEmailAsync(StudentEmail) is null)
            await factory.CreateUserAsync(StudentEmail, StudentPassword, Roles.Student);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private Task<HttpClient> AdminAsync() => factory.SignedInAsync(ApiFactory.AdminEmail, ApiFactory.AdminPassword);
    private Task<HttpClient> StudentAsync() => factory.SignedInAsync(StudentEmail, StudentPassword);

    private static readonly Guid It = SeedIds.For("department:IT");

    // ---------- access ----------

    [Fact]
    public async Task Reading_needs_a_sign_in_and_writing_needs_the_admin_role()
    {
        var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/subjects")).StatusCode);

        var student = await StudentAsync();
        var list = await Ok(await student.GetAsync("/api/v1/subjects?pageSize=5"));
        Assert.Equal(5, list.GetProperty("items").GetArrayLength());
        Assert.True(list.GetProperty("total").GetInt32() >= 20);

        var create = await student.PostAsJsonAsync("/api/v1/subjects",
            new { code = "IN9999", name = "Forbidden", departmentId = It, credits = 3, weeklyHours = 3 });
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    // ---------- CRUD ----------

    [Fact]
    public async Task An_admin_creates_reads_updates_and_soft_deletes_a_department()
    {
        var admin = await AdminAsync();
        var code = Letters(6);

        var created = await Ok(await admin.PostAsJsonAsync("/api/v1/departments",
            new { code, name = "Department of Testing" }), HttpStatusCode.Created);
        var id = created.GetProperty("id").GetGuid();

        var updated = await Ok(await admin.PutAsJsonAsync($"/api/v1/departments/{id}",
            new { code, name = "Department of Quality" }));
        Assert.Equal("Department of Quality", updated.GetProperty("name").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/departments/{id}")).StatusCode);
        await Problem(await admin.GetAsync($"/api/v1/departments/{id}"), HttpStatusCode.NotFound, "NOT_FOUND");

        // Soft delete: the row is kept with deleted_at set.
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var row = db.Departments.IgnoreQueryFilters().FirstOrDefault(d => d.Id == id);
        Assert.NotNull(row?.DeletedAt);
    }

    [Fact]
    public async Task A_bad_subject_code_is_refused_with_a_validation_error()
    {
        var admin = await AdminAsync();

        var problem = await Problem(await admin.PostAsJsonAsync("/api/v1/subjects",
                new { code = "IN21", name = "Too short", departmentId = It, credits = 3, weeklyHours = 3 }),
            HttpStatusCode.BadRequest, "VALIDATION");

        Assert.True(problem.GetProperty("errors").TryGetProperty("Code", out _));
    }

    [Fact]
    public async Task A_subject_that_still_has_offerings_cannot_be_deleted()
    {
        var admin = await AdminAsync();

        var problem = await Problem(await admin.DeleteAsync($"/api/v1/subjects/{SeedIds.For("subject:IN2101")}"),
            HttpStatusCode.Conflict, "IN_USE");

        Assert.Matches(@"^IN2101 has \d+ offerings", problem.GetProperty("detail").GetString());
    }

    // ---------- semester status rules ----------

    [Fact]
    public async Task Semester_status_only_moves_forward_and_only_one_can_be_active()
    {
        var admin = await AdminAsync();
        var start = NextMonday(new DateOnly(2031, 3, 1));
        var body = new Dictionary<string, object>
        {
            ["academicYear"] = "2031/2032", ["number"] = 1,
            ["startDate"] = start, ["endDate"] = start.AddDays(60), ["status"] = "DRAFT",
        };

        var created = await Ok(await admin.PostAsJsonAsync("/api/v1/semesters", body), HttpStatusCode.Created);
        var id = created.GetProperty("id").GetGuid();

        body["status"] = "CLOSED";
        await Problem(await admin.PutAsJsonAsync($"/api/v1/semesters/{id}", body),
            HttpStatusCode.Conflict, "INVALID_STATUS_CHANGE");

        // The seeded 2026/2027 S1 is ACTIVE.
        body["status"] = "ACTIVE";
        var problem = await Problem(await admin.PutAsJsonAsync($"/api/v1/semesters/{id}", body),
            HttpStatusCode.Conflict, "ANOTHER_SEMESTER_ACTIVE");
        Assert.Contains("2026/2027 S1", problem.GetProperty("detail").GetString());

        body["academicYear"] = "2031/2032"; body["number"] = 2; body["status"] = "CLOSED";
        await Problem(await admin.PostAsJsonAsync("/api/v1/semesters", body),
            HttpStatusCode.Conflict, "INVALID_STATUS_CHANGE");
    }

    [Fact]
    public async Task A_closed_semester_and_its_offerings_and_calendar_events_are_frozen()
    {
        var admin = await AdminAsync();
        var start = NextMonday(new DateOnly(2032, 3, 1));
        var semester = new Semester
        {
            AcademicYear = "2032/2033", Number = 1, StartDate = start, EndDate = start.AddDays(60),
            Status = SemesterStatus.Closed,
        };
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.Semesters.Add(semester);
            await db.SaveChangesAsync();
        }

        await Problem(await admin.PostAsJsonAsync("/api/v1/offerings", new
        {
            semesterId = semester.Id, subjectId = SeedIds.For("subject:IN2101"),
            batchId = SeedIds.For("batch:IT:2024"), expectedStudents = 100,
        }), HttpStatusCode.Conflict, "SEMESTER_CLOSED");

        await Problem(await admin.PostAsJsonAsync("/api/v1/calendar-events", new
        {
            semesterId = semester.Id, startsOn = start, endsOn = start, type = "HOLIDAY", name = "Poya",
        }), HttpStatusCode.Conflict, "SEMESTER_CLOSED");

        await Problem(await admin.PutAsJsonAsync($"/api/v1/semesters/{semester.Id}", new
        {
            academicYear = "2032/2033", number = 1, startDate = start, endDate = start.AddDays(60), status = "CLOSED",
        }), HttpStatusCode.Conflict, "SEMESTER_CLOSED");
    }

    // ---------- teaching weeks ----------

    [Fact]
    public async Task Teaching_weeks_skip_an_exam_week_and_number_odd_and_even_weeks()
    {
        var admin = await AdminAsync();
        var start = NextMonday(new DateOnly(2033, 3, 1));

        // Six weeks: a Poya holiday on the Monday of week 2 and an exam week in week 4.
        var semester = await Ok(await admin.PostAsJsonAsync("/api/v1/semesters", new
        {
            academicYear = "2033/2034", number = 1, startDate = start, endDate = start.AddDays(7 * 6 - 3), status = "DRAFT",
        }), HttpStatusCode.Created);
        var id = semester.GetProperty("id").GetGuid();

        await Ok(await admin.PostAsJsonAsync("/api/v1/calendar-events", new
        {
            semesterId = id, startsOn = start.AddDays(7), endsOn = start.AddDays(7), type = "HOLIDAY", name = "Poya",
        }), HttpStatusCode.Created);

        // Read once so the calendar is cached, then add the exam week: the cache must be cleared.
        Assert.Equal(6, (await Ok(await admin.GetAsync($"/api/v1/semesters/{id}/teaching-weeks"))).GetArrayLength());

        await Ok(await admin.PostAsJsonAsync("/api/v1/calendar-events", new
        {
            semesterId = id, startsOn = start.AddDays(21), endsOn = start.AddDays(25), type = "EXAM_WEEK", name = "Mid-semester exams",
        }), HttpStatusCode.Created);

        var weeks = await Ok(await admin.GetAsync($"/api/v1/semesters/{id}/teaching-weeks"));

        Assert.Equal(5, weeks.GetArrayLength());
        Assert.Equal(4, weeks[1].GetProperty("teachingDays").GetArrayLength()); // Poya Monday is off
        Assert.Equal("EVEN", weeks[1].GetProperty("parity").GetString());

        // The exam week is not numbered: teaching week 4 is the fifth calendar week.
        Assert.Equal(4, weeks[3].GetProperty("number").GetInt32());
        Assert.Equal(start.AddDays(28).ToString("yyyy-MM-dd"), weeks[3].GetProperty("startsOn").GetString());
    }
}

