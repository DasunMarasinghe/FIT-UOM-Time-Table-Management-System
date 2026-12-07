using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Data;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Identity;
using static Timetable.Api.Tests.Academic.AcademicTestHelpers;

namespace Timetable.Api.Tests.Academic;

/// <summary>CSV bulk import with row-level validation (Member 2). Runs on in-memory SQLite.</summary>
public class ImportApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string StudentEmail = "import-student@test.local";
    private const string StudentPassword = "Student123";

    public async Task InitializeAsync()
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AcademicSeeder>().SeedAsync();
        if (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByEmailAsync(StudentEmail) is null)
            await factory.CreateUserAsync(StudentEmail, StudentPassword, Roles.Student);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private Task<HttpClient> AdminAsync() => factory.SignedInAsync(ApiFactory.AdminEmail, ApiFactory.AdminPassword);

    private static Task<HttpResponseMessage> Upload(HttpClient client, string kind, string csv, string mode = "check")
    {
        var content = new MultipartFormDataContent
        {
            { new StringContent(csv, Encoding.UTF8, "text/csv"), "file", $"{kind}.csv" }
        };
        return client.PostAsync($"/api/v1/imports/{kind}?mode={mode}", content);
    }

    private async Task<bool> SubjectExistsAsync(string code)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Subjects.AnyAsync(s => s.Code == code);
    }

    private static JsonElement ErrorOnRow(JsonElement report, int row) =>
        report.GetProperty("errors").EnumerateArray().Single(e => e.GetProperty("row").GetInt32() == row);

    [Fact]
    public async Task Check_mode_reports_each_bad_row_with_its_row_and_column_and_saves_nothing()
    {
        var admin = await AdminAsync();
        var csv = """
            code,name,department_code,credits,weekly_hours
            XA9101,Test Subject One,IT,3,3
            BAD,Bad Code,IT,3,3
            XA9102,Unknown Department,ZZ,3,3
            XA9103,Bad Credits,IT,abc,3
            """;

        var report = await Ok(await Upload(admin, "subjects", csv));

        Assert.Equal("CHECK", report.GetProperty("mode").GetString());
        Assert.Equal(4, report.GetProperty("totalRows").GetInt32());
        Assert.Equal(1, report.GetProperty("imported").GetInt32());
        Assert.Equal(3, report.GetProperty("failed").GetInt32());

        Assert.Equal("code", ErrorOnRow(report, 3).GetProperty("column").GetString());
        Assert.Equal("department_code", ErrorOnRow(report, 4).GetProperty("column").GetString());
        Assert.Contains("Unknown department 'ZZ'", ErrorOnRow(report, 4).GetProperty("message").GetString());
        Assert.Equal("credits", ErrorOnRow(report, 5).GetProperty("column").GetString());

        Assert.False(await SubjectExistsAsync("XA9101"));
    }

    [Fact]
    public async Task Import_mode_saves_the_valid_rows_and_a_second_import_flags_every_row_as_a_duplicate()
    {
        var admin = await AdminAsync();
        var csv = """
            code,name,department_code,credits,weekly_hours
            XB9201,Imported One,IT,3,3
            xb9202,Imported Two (lower-case code),CM,2,2
            """;

        var first = await Ok(await Upload(admin, "subjects", csv, "import"));
        Assert.Equal(2, first.GetProperty("imported").GetInt32());
        Assert.True(await SubjectExistsAsync("XB9201"));
        Assert.True(await SubjectExistsAsync("XB9202"));

        var second = await Ok(await Upload(admin, "subjects", csv, "import"));
        Assert.Equal(0, second.GetProperty("imported").GetInt32());
        Assert.Equal(2, second.GetProperty("failed").GetInt32());
        Assert.All(second.GetProperty("errors").EnumerateArray(),
            e => Assert.Contains("already exists", e.GetProperty("message").GetString()));
    }

    [Fact]
    public async Task A_row_repeated_in_the_same_file_is_reported_against_the_first_one()
    {
        var admin = await AdminAsync();
        var csv = """
            name,programme_code,intake_year,size
            AI 2026 Batch,AI,2026,50
            AI 2026 Batch again,AI,2026,50
            """;

        var report = await Ok(await Upload(admin, "batches", csv, "import"));

        Assert.Equal(1, report.GetProperty("imported").GetInt32());
        Assert.Contains("first on row 2", ErrorOnRow(report, 3).GetProperty("message").GetString());
    }

    [Fact]
    public async Task Lecturers_import_with_or_without_an_email()
    {
        var admin = await AdminAsync();
        var email = $"new.lecturer.{Guid.NewGuid():N}@fit.example.lk";
        var csv = $"""
            full_name,email,department_code,title,max_weekly_hours
            New Lecturer,{email},IT,Dr.,12
            Visiting Lecturer,,IDS,Mr.,6
            Bad Hours,,IT,Ms.,99
            """;

        var report = await Ok(await Upload(admin, "lecturers", csv, "import"));

        Assert.Equal(2, report.GetProperty("imported").GetInt32());
        Assert.Equal("max_weekly_hours", ErrorOnRow(report, 4).GetProperty("column").GetString());
    }

    [Fact]
    public async Task A_file_without_the_required_columns_is_refused()
    {
        var admin = await AdminAsync();

        var problem = await Problem(await Upload(admin, "subjects", "code,name\nXC9301,No department\n"),
            HttpStatusCode.BadRequest, "MISSING_COLUMNS");

        Assert.Contains("department_code", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Only_an_admin_can_import()
    {
        var student = await factory.SignedInAsync(StudentEmail, StudentPassword);

        var response = await Upload(student, "subjects", "code,name,department_code,credits,weekly_hours\n");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
