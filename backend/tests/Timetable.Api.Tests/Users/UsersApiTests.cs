using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Timetable.Api.Data;
using Timetable.Api.Data.Seed;
using Timetable.Api.Contracts.Auth;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Tests.Users;

/// <summary>Users &amp; Access: only an admin can list and create accounts.</summary>
public class UsersApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string Users = "/api/v1/users";
    private static readonly Guid ItBatch2024 = SeedIds.For("batch:IT:2024");

    public async Task InitializeAsync()
    {
        // Batches for the student tests (does nothing after the first run).
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AcademicSeeder>().SeedAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<HttpClient> SignedInAsync(string email, string password)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
        return client;
    }

    private Task<HttpClient> AdminAsync() => SignedInAsync(ApiFactory.AdminEmail, ApiFactory.AdminPassword);

    private static string NewEmail() => $"kamal-{Guid.NewGuid():N}@test.local";

    private static object Student(string email, string password = "Student123", Guid? batchId = null) => new
    {
        email,
        fullName = "Kamal Perera",
        password,
        role = Roles.Student,
        batchId = batchId ?? ItBatch2024,
    };

    private static async Task<JsonElement> Problem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == status, $"{response.StatusCode}: {body}");
        Assert.Equal(code, body.GetProperty("code").GetString());
        return body;
    }

    [Fact]
    public async Task An_admin_creates_a_student_who_can_then_sign_in_and_see_their_batch()
    {
        var admin = await AdminAsync();
        var email = NewEmail();

        var response = await admin.PostAsJsonAsync(Users, Student(email));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(email, created.GetProperty("email").GetString());
        Assert.Equal("IT 2024 Batch", created.GetProperty("batchName").GetString());
        Assert.Equal(Roles.Student, created.GetProperty("roles")[0].GetString());

        // The new student signs in with their own password.
        var student = await SignedInAsync(email, "Student123");
        var profile = await student.GetFromJsonAsync<JsonElement>("/api/v1/student/profile");
        Assert.Equal("Kamal Perera", profile.GetProperty("fullName").GetString());
        Assert.Equal(ItBatch2024, profile.GetProperty("batchId").GetGuid());
    }

    [Fact]
    public async Task The_list_shows_new_students_and_filters_by_role_and_search()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        (await admin.PostAsJsonAsync(Users, Student(email))).EnsureSuccessStatusCode();

        var students = await admin.GetFromJsonAsync<JsonElement>($"{Users}?role=Student&pageSize=100");
        var rows = students.GetProperty("items").EnumerateArray().ToList();
        Assert.Contains(rows, r => r.GetProperty("email").GetString() == email);
        Assert.All(rows, r => Assert.Contains("Student", r.GetProperty("roles").EnumerateArray().Select(x => x.GetString())));
        Assert.DoesNotContain(rows, r => r.GetProperty("email").GetString() == ApiFactory.AdminEmail);

        var search = await admin.GetFromJsonAsync<JsonElement>($"{Users}?search={email[..20].ToUpperInvariant()}");
        var found = Assert.Single(search.GetProperty("items").EnumerateArray());
        Assert.Equal("IT 2024 Batch", found.GetProperty("batchName").GetString());
    }

    [Fact]
    public async Task A_student_needs_a_batch_that_exists()
    {
        var admin = await AdminAsync();

        var missing = await admin.PostAsJsonAsync(Users, new
        {
            email = NewEmail(), fullName = "No Batch", password = "Student123", role = Roles.Student,
        });
        var body = await Problem(missing, HttpStatusCode.BadRequest, "VALIDATION");
        Assert.Equal("Choose the student's batch.", body.GetProperty("errors").GetProperty("BatchId")[0].GetString());

        var unknown = await admin.PostAsJsonAsync(Users, Student(NewEmail(), batchId: Guid.NewGuid()));
        await Problem(unknown, HttpStatusCode.BadRequest, "VALIDATION");
    }

    [Fact]
    public async Task A_weak_password_is_rejected_with_the_reasons()
    {
        var admin = await AdminAsync();

        var response = await admin.PostAsJsonAsync(Users, Student(NewEmail(), password: "weak"));

        var body = await Problem(response, HttpStatusCode.BadRequest, "VALIDATION");
        Assert.True(body.GetProperty("errors").GetProperty("password").GetArrayLength() > 0);
    }

    [Fact]
    public async Task An_email_can_only_be_used_once()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        (await admin.PostAsJsonAsync(Users, Student(email))).EnsureSuccessStatusCode();

        var again = await admin.PostAsJsonAsync(Users, Student(email.ToUpperInvariant()));

        await Problem(again, HttpStatusCode.Conflict, "DUPLICATE");
    }

    [Fact]
    public async Task An_unknown_role_is_rejected()
    {
        var admin = await AdminAsync();

        var response = await admin.PostAsJsonAsync(Users, new
        {
            email = NewEmail(), fullName = "Someone", password = "Student123", role = "SuperUser",
        });

        await Problem(response, HttpStatusCode.BadRequest, "VALIDATION");
    }

    [Fact]
    public async Task A_student_cannot_list_or_create_users()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        (await admin.PostAsJsonAsync(Users, Student(email))).EnsureSuccessStatusCode();
        var student = await SignedInAsync(email, "Student123");

        Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(Users)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await student.PostAsJsonAsync(Users, Student(NewEmail()))).StatusCode);
    }

    [Fact]
    public async Task Anonymous_callers_get_401()
    {
        var response = await factory.CreateClient().GetAsync(Users);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
