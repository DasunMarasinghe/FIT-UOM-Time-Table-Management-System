using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Data;
using Timetable.Api.Data.Seed;
using Timetable.Api.Contracts.Auth;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Tests.Student;

/// <summary>
/// The student-only endpoints: who may call them and what a student gets back.
/// (Which classes a student sees is tested against PostgreSQL in StudentTimetableApiTests.)
/// </summary>
public class StudentApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Profile = "/api/v1/student/profile";
    private const string Occurrences = "/api/v1/student/occurrences";
    private const string Week = "?from=2026-12-07&to=2026-12-13";

    private const string Password = "TestStudent123";
    private static readonly Guid ItBatch2024 = SeedIds.For("batch:IT:2024");

    private async Task<HttpClient> SignedInAsync(string email, string password)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
        return client;
    }

    /// <summary>Creates a student (optionally in the seeded IT 2024 batch) and signs them in.</summary>
    private async Task<HttpClient> StudentAsync(bool inBatch)
    {
        var email = $"student-{Guid.NewGuid():N}@test.local";

        using (var scope = factory.Services.CreateScope())
        {
            if (inBatch)
            {
                // Adds departments, programmes and batches once; later calls do nothing.
                await scope.ServiceProvider.GetRequiredService<AcademicSeeder>().SeedAsync();
            }

            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var student = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Test Student",
                BatchId = inBatch ? ItBatch2024 : null,
            };
            var created = await users.CreateAsync(student, Password);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
            await users.AddToRoleAsync(student, Roles.Student);
        }

        return await SignedInAsync(email, Password);
    }

    [Theory]
    [InlineData(Profile)]
    [InlineData(Occurrences + Week)]
    public async Task Anonymous_callers_get_401(string url)
    {
        var response = await factory.CreateClient().GetAsync(url);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(Profile)]
    [InlineData(Occurrences + Week)]
    public async Task An_admin_is_not_allowed_to_use_student_endpoints(string url)
    {
        var admin = await SignedInAsync(ApiFactory.AdminEmail, ApiFactory.AdminPassword);

        var response = await admin.GetAsync(url);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData(Roles.Lecturer)]
    [InlineData(Roles.Coordinator)]
    public async Task Other_staff_roles_are_not_allowed_either(string role)
    {
        var email = $"{role.ToLowerInvariant()}-{Guid.NewGuid():N}@test.local";
        await factory.CreateUserAsync(email, Password, role);
        var client = await SignedInAsync(email, Password);

        var response = await client.GetAsync(Profile);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task A_student_sees_their_own_profile_and_batch()
    {
        var student = await StudentAsync(inBatch: true);

        var response = await student.GetAsync(Profile);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Test Student", body.GetProperty("fullName").GetString());
        Assert.Equal(ItBatch2024, body.GetProperty("batchId").GetGuid());
        Assert.Equal("IT 2024 Batch", body.GetProperty("batchName").GetString());
        Assert.Equal("BSc (Hons) in Information Technology", body.GetProperty("programmeName").GetString());
        Assert.Equal(2024, body.GetProperty("intakeYear").GetInt32());
    }

    [Fact]
    public async Task A_student_without_a_batch_gets_an_empty_batch_and_no_classes()
    {
        var student = await StudentAsync(inBatch: false);

        var profile = await student.GetFromJsonAsync<JsonElement>(Profile);
        Assert.Equal(JsonValueKind.Null, profile.GetProperty("batchId").ValueKind);
        Assert.Equal(JsonValueKind.Null, profile.GetProperty("batchName").ValueKind);

        var classes = await student.GetFromJsonAsync<JsonElement>(Occurrences + Week);
        Assert.Equal(0, classes.GetArrayLength());
    }

    [Theory]
    [InlineData("?from=2026-12-13&to=2026-12-07")] // To before From
    [InlineData("?from=2026-12-01&to=2027-03-01")] // more than 62 days
    public async Task A_bad_date_range_is_a_400(string range)
    {
        var student = await StudentAsync(inBatch: false);

        var response = await student.GetAsync(Occurrences + range);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("VALIDATION", body.GetProperty("code").GetString());
    }
}
