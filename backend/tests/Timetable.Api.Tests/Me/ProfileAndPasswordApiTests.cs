using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Timetable.Api.Contracts.Auth;
using Timetable.Api.Data;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Notifications.Email;
using Timetable.Api.Tests.Infrastructure;

namespace Timetable.Api.Tests.Me;

/// <summary>My Profile (screen 29): own details, changing the password, and resetting it by email.</summary>
public class ProfileAndPasswordApiTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    private const string Profile = "/api/v1/me/profile";
    private const string Password = "TestUser123";

    private sealed class FakeSender : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = [];

        public Task SendAsync(EmailMessage message, CancellationToken ct)
        {
            lock (Sent) Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    private readonly FakeSender _mail = new();

    public async Task InitializeAsync()
    {
        // Lecturers and departments for the lecturer profile test (does nothing after the first run).
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AcademicSeeder>().SeedAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>The API with emails caught by <see cref="_mail"/> instead of being sent.</summary>
    private WebApplicationFactoryClientSource Api() => new(factory.WithWebHostBuilder(b =>
        b.ConfigureTestServices(s =>
        {
            s.RemoveAll<IEmailSender>();
            s.AddSingleton<IEmailSender>(_mail);
        })));

    private sealed class WebApplicationFactoryClientSource(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> app)
    {
        public HttpClient Anonymous() => app.CreateClient();

        public async Task<HttpClient> SignedInAsync(string email, string password)
        {
            var client = app.CreateClient();
            var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
            response.EnsureSuccessStatusCode();
            var auth = await response.Content.ReadFromJsonAsync<AuthResponse>();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.Token);
            return client;
        }

        public async Task<HttpStatusCode> LoginStatusAsync(string email, string password) =>
            (await app.CreateClient().PostAsJsonAsync("/api/auth/login", new { email, password })).StatusCode;
    }

    private async Task<string> NewUserAsync(string role = Roles.Student)
    {
        var email = $"profile-{Guid.NewGuid():N}@test.local";
        await factory.CreateUserAsync(email, Password, role);
        return email;
    }

    private static async Task<JsonElement> Problem(HttpResponseMessage response, string field)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{response.StatusCode}: {body}");
        Assert.Equal("VALIDATION", body.GetProperty("code").GetString());
        Assert.True(body.GetProperty("errors").TryGetProperty(field, out _), body.ToString());
        return body;
    }

    // ---------- Profile ----------

    [Fact]
    public async Task Anyone_signed_in_reads_and_edits_their_own_name_and_phone()
    {
        var email = await NewUserAsync();
        var client = await Api().SignedInAsync(email, Password);

        var before = await client.GetFromJsonAsync<JsonElement>(Profile);
        Assert.Equal(email, before.GetProperty("email").GetString());
        Assert.Equal("Test User", before.GetProperty("fullName").GetString());
        Assert.Equal(Roles.Student, before.GetProperty("roles")[0].GetString());

        var saved = await client.PutAsJsonAsync(Profile, new { fullName = "  Nimal Silva ", phoneNumber = "+94 71 234 5678" });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        var after = await client.GetFromJsonAsync<JsonElement>(Profile);
        Assert.Equal("Nimal Silva", after.GetProperty("fullName").GetString());
        Assert.Equal("+94 71 234 5678", after.GetProperty("phoneNumber").GetString());
        Assert.Equal(email, after.GetProperty("email").GetString()); // email is not editable here

        // Clearing the phone number is allowed.
        (await client.PutAsJsonAsync(Profile, new { fullName = "Nimal Silva", phoneNumber = "" })).EnsureSuccessStatusCode();
        Assert.Equal(JsonValueKind.Null,
            (await client.GetFromJsonAsync<JsonElement>(Profile)).GetProperty("phoneNumber").ValueKind);
    }

    [Fact]
    public async Task A_blank_name_or_a_bad_phone_number_is_rejected()
    {
        var client = await Api().SignedInAsync(await NewUserAsync(), Password);

        await Problem(await client.PutAsJsonAsync(Profile, new { fullName = " ", phoneNumber = (string?)null }), "FullName");
        await Problem(await client.PutAsJsonAsync(Profile, new { fullName = "Nimal", phoneNumber = "call me" }), "PhoneNumber");
    }

    [Fact]
    public async Task A_linked_lecturer_sees_their_title_and_department()
    {
        var email = await NewUserAsync(Roles.Lecturer);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var userId = (await db.Users.SingleAsync(u => u.Email == email)).Id;
            var record = await db.Lecturers.SingleAsync(l => l.Id == SeedIds.For("lecturer:Sanduni Rathnayake"));
            record.UserId = userId;
            await db.SaveChangesAsync();
        }

        var profile = await (await Api().SignedInAsync(email, Password)).GetFromJsonAsync<JsonElement>(Profile);

        Assert.Equal("Dr.", profile.GetProperty("lecturerTitle").GetString());
        Assert.Equal(SeedIds.For("lecturer:Sanduni Rathnayake"), profile.GetProperty("lecturerId").GetGuid());
        Assert.False(string.IsNullOrEmpty(profile.GetProperty("department").GetString()));
    }

    [Fact]
    public async Task The_profile_needs_a_signed_in_user()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Api().Anonymous().GetAsync(Profile)).StatusCode);
    }

    // ---------- Change password ----------

    [Fact]
    public async Task A_user_changes_their_password_with_the_current_one()
    {
        var api = Api();
        var email = await NewUserAsync();
        var client = await api.SignedInAsync(email, Password);

        var wrong = await client.PostAsJsonAsync("/api/auth/change-password",
            new { currentPassword = "NotMine123", newPassword = "NewPassword123" });
        await Problem(wrong, "currentPassword");

        var weak = await client.PostAsJsonAsync("/api/auth/change-password",
            new { currentPassword = Password, newPassword = "weak" });
        await Problem(weak, "newPassword");

        var ok = await client.PostAsJsonAsync("/api/auth/change-password",
            new { currentPassword = Password, newPassword = "NewPassword123" });
        Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);

        Assert.Equal(HttpStatusCode.OK, await api.LoginStatusAsync(email, "NewPassword123"));
        Assert.Equal(HttpStatusCode.Unauthorized, await api.LoginStatusAsync(email, Password));
    }

    // ---------- Forgot / reset password ----------

    [Fact]
    public async Task A_reset_link_is_emailed_and_sets_a_new_password_once()
    {
        var api = Api();
        var email = await NewUserAsync();

        var asked = await api.Anonymous().PostAsJsonAsync("/api/auth/forgot-password", new { email });
        Assert.Equal(HttpStatusCode.Accepted, asked.StatusCode);

        var message = Assert.Single(_mail.Sent, m => m.ToAddress == email);
        var link = message.TextBody.Split('\n').Single(l => l.Contains("/reset-password?"));
        var query = QueryHelpers.ParseQuery(new Uri(link.Trim()).Query);
        Assert.Equal(email, query["email"].ToString());
        var token = query["token"].ToString();

        var reset = await api.Anonymous().PostAsJsonAsync("/api/auth/reset-password",
            new { email, token, newPassword = "ResetPassword123" });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await api.LoginStatusAsync(email, "ResetPassword123"));

        // The same link does not work twice.
        var again = await api.Anonymous().PostAsJsonAsync("/api/auth/reset-password",
            new { email, token, newPassword = "AnotherOne123" });
        await Problem(again, "token");
    }

    [Fact]
    public async Task Unknown_emails_get_the_same_answer_and_no_email()
    {
        var api = Api();
        var email = $"nobody-{Guid.NewGuid():N}@test.local";

        var asked = await api.Anonymous().PostAsJsonAsync("/api/auth/forgot-password", new { email });

        Assert.Equal(HttpStatusCode.Accepted, asked.StatusCode);
        Assert.DoesNotContain(_mail.Sent, m => m.ToAddress == email);

        // Resetting an unknown account looks like a bad link, not "no such account".
        var reset = await api.Anonymous().PostAsJsonAsync("/api/auth/reset-password",
            new { email, token = "made-up", newPassword = "ResetPassword123" });
        await Problem(reset, "token");
    }

    [Fact]
    public async Task A_made_up_token_or_a_weak_password_is_rejected()
    {
        var api = Api();
        var email = await NewUserAsync();

        var bad = await api.Anonymous().PostAsJsonAsync("/api/auth/reset-password",
            new { email, token = "made-up", newPassword = "ResetPassword123" });
        await Problem(bad, "token");

        await api.Anonymous().PostAsJsonAsync("/api/auth/forgot-password", new { email });
        var link = Assert.Single(_mail.Sent, m => m.ToAddress == email).TextBody
            .Split('\n').Single(l => l.Contains("/reset-password?"));
        var token = QueryHelpers.ParseQuery(new Uri(link.Trim()).Query)["token"].ToString();

        var weak = await api.Anonymous().PostAsJsonAsync("/api/auth/reset-password",
            new { email, token, newPassword = "weak" });
        await Problem(weak, "newPassword");
        Assert.Equal(HttpStatusCode.OK, await api.LoginStatusAsync(email, Password)); // unchanged
    }
}
