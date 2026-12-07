using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Academic;
using static Timetable.Api.Tests.Academic.AcademicTestHelpers;

namespace Timetable.Api.Tests.Academic;

/// <summary>
/// Academic data against real PostgreSQL (Docker Desktop must be running): semester rollover,
/// DUPLICATE errors and search. Rollover needs PostgreSQL because it generates and clash-checks classes.
/// </summary>
public class AcademicPostgresApiTests(PostgresApiFactory factory) : IClassFixture<PostgresApiFactory>
{
    /// <summary>A weekly two-hour lecture on the given day for one of the scenario's offerings.</summary>
    private static object Session(Guid offeringId, Guid lecturerId, Guid hallId, string day = "MONDAY") => new
    {
        offeringId, lecturerId, hallId, dayOfWeek = day,
        startTime = "08:15:00", endTime = "10:15:00",
        sessionType = "LECTURE", recurrence = "WEEKLY", isOnline = false,
    };

    /// <summary>
    /// A DRAFT target one academic year after the scenario's ("Y+1/Y+2", number 2 so it never collides
    /// with another scenario's S1). Its dates default to September of Y+1, where no other test has classes.
    /// </summary>
    private async Task<Guid> CreateTargetAsync(Scenario s, DateOnly? start = null)
    {
        var year = s.FirstMonday.Year;
        var first = start ?? NextMonday(new DateOnly(year + 1, 9, 1));
        var target = new Semester
        {
            AcademicYear = $"{year + 1}/{year + 2}", Number = 2,
            StartDate = first, EndDate = first.AddDays(7 * 10 - 3), Status = SemesterStatus.Draft,
        };
        await factory.WithDbAsync(async db =>
        {
            db.Semesters.Add(target);
            await db.SaveChangesAsync();
        });
        return target.Id;
    }

    [Fact]
    public async Task Rollover_copies_offerings_allocations_and_sessions_moving_batches_to_the_next_intake()
    {
        var s = await factory.CreateScenarioAsync();
        var admin = await factory.ClientAsync();
        await Ok(await admin.PostAsJsonAsync("/api/v1/sessions", Session(s.It2101, s.LecturerA, s.NextHall())), HttpStatusCode.Created);
        await Ok(await admin.PostAsJsonAsync("/api/v1/sessions", Session(s.It2111, s.LecturerB, s.NextHall(), "TUESDAY")), HttpStatusCode.Created);
        var targetId = await CreateTargetAsync(s);

        var report = await Ok(await admin.PostAsJsonAsync(
            $"/api/v1/semesters/{s.SemesterId}/rollover", new { targetSemesterId = targetId }));

        Assert.Equal(1, report.GetProperty("yearShift").GetInt32());
        Assert.Equal(3, report.GetProperty("offeringsCopied").GetInt32());
        Assert.Equal(9, report.GetProperty("allocationsCopied").GetInt32());
        Assert.Equal(2, report.GetProperty("sessionsCopied").GetInt32());
        Assert.Equal(20, report.GetProperty("classesCreated").GetInt32()); // 10 teaching weeks x 2 sessions
        Assert.Equal(0, report.GetProperty("clashes").GetArrayLength());

        // The 2024 batches' subjects now belong to the 2025 batches.
        var offerings = await Ok(await admin.GetAsync($"/api/v1/offerings?semesterId={targetId}"));
        Assert.All(offerings.GetProperty("items").EnumerateArray(),
            o => Assert.EndsWith("2025 Batch", o.GetProperty("batchName").GetString()));

        // The target is no longer empty, so a second rollover is refused.
        await Problem(await admin.PostAsJsonAsync(
                $"/api/v1/semesters/{s.SemesterId}/rollover", new { targetSemesterId = targetId }),
            HttpStatusCode.Conflict, "TARGET_NOT_EMPTY");

        // A subject with classes reports them when someone tries to delete it.
        var problem = await Problem(await admin.DeleteAsync($"/api/v1/subjects/{SeedIds.For("subject:IN2111")}"),
            HttpStatusCode.Conflict, "IN_USE");
        Assert.Matches(@"IN2111 has \d+ offerings and \d+ classes", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task A_copied_class_that_no_longer_fits_is_reported_and_blocks_activation()
    {
        var s = await factory.CreateScenarioAsync();
        var other = await factory.CreateScenarioAsync();
        var admin = await factory.ClientAsync();

        // Lecturer A teaches on Monday 08:15 in both scenarios' semesters.
        await Ok(await admin.PostAsJsonAsync("/api/v1/sessions", Session(s.It2101, s.LecturerA, s.NextHall())), HttpStatusCode.Created);
        await Ok(await admin.PostAsJsonAsync("/api/v1/sessions", Session(other.It2101, other.LecturerA, other.NextHall())), HttpStatusCode.Created);

        // The target runs on the other semester's dates, so the copied lecture hits lecturer A's class there.
        var targetId = await CreateTargetAsync(s, other.FirstMonday);

        var report = await Ok(await admin.PostAsJsonAsync(
            $"/api/v1/semesters/{s.SemesterId}/rollover", new { targetSemesterId = targetId }));

        Assert.Equal(1, report.GetProperty("sessionsCopied").GetInt32());
        Assert.Equal(0, report.GetProperty("classesCreated").GetInt32());
        var clash = Assert.Single(report.GetProperty("clashes").EnumerateArray());
        Assert.Contains("IN2101 for IT 2025 Batch", clash.GetProperty("item").GetString());
        Assert.Contains(clash.GetProperty("problems").EnumerateArray(),
            p => p.GetString()!.Contains("Nadeesha Perera is already teaching"));

        // Activating is refused while that session has no classes.
        var target = await Ok(await admin.GetAsync($"/api/v1/semesters/{targetId}"));
        var problem = await Problem(await admin.PutAsJsonAsync($"/api/v1/semesters/{targetId}", new
        {
            academicYear = target.GetProperty("academicYear").GetString(),
            number = 2,
            startDate = target.GetProperty("startDate").GetString(),
            endDate = target.GetProperty("endDate").GetString(),
            status = "ACTIVE",
        }), HttpStatusCode.Conflict, "UNRESOLVED_CLASHES");
        Assert.Contains("IN2101 for IT 2025 Batch", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Rollover_only_fills_a_draft_semester_and_needs_a_coordinator_or_admin()
    {
        var s = await factory.CreateScenarioAsync();
        var targetId = await CreateTargetAsync(s);
        await factory.WithDbAsync(async db =>
        {
            var target = await db.Semesters.SingleAsync(x => x.Id == targetId);
            target.Status = SemesterStatus.Closed;
            await db.SaveChangesAsync();
        });

        var student = await factory.ClientAsync(PostgresApiFactory.StudentEmail, PostgresApiFactory.StudentPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.PostAsJsonAsync(
            $"/api/v1/semesters/{s.SemesterId}/rollover", new { targetSemesterId = targetId })).StatusCode);

        var coordinator = await factory.ClientAsync(PostgresApiFactory.CoordinatorEmail, PostgresApiFactory.CoordinatorPassword);
        await Problem(await coordinator.PostAsJsonAsync(
                $"/api/v1/semesters/{s.SemesterId}/rollover", new { targetSemesterId = targetId }),
            HttpStatusCode.Conflict, "TARGET_NOT_DRAFT");
    }

    [Fact]
    public async Task A_duplicate_subject_code_is_refused_and_search_ignores_case()
    {
        var admin = await factory.ClientAsync();
        var code = Letters(2) + Random.Shared.Next(1000, 9999);
        var body = new { code, name = "Advanced Testing Methods", departmentId = SeedIds.For("department:IT"), credits = 3, weeklyHours = 3 };

        await Ok(await admin.PostAsJsonAsync("/api/v1/subjects", body), HttpStatusCode.Created);
        await Problem(await admin.PostAsJsonAsync("/api/v1/subjects", body), HttpStatusCode.Conflict, "DUPLICATE");

        var found = await Ok(await admin.GetAsync("/api/v1/subjects?search=advanced%20TESTING"));
        Assert.Contains(found.GetProperty("items").EnumerateArray(), s => s.GetProperty("code").GetString() == code);
    }
}
