using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Timetable.Api.Data;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Identity;
using Timetable.Api.Services.Auth;

namespace Timetable.Api.Tests.Auth;

/// <summary>Keycloak enabled: Keycloak signs people in, this API keeps their roles and data.</summary>
public class KeycloakAuthTests(KeycloakApiFactory factory) : IClassFixture<KeycloakApiFactory>, IAsyncLifetime
{
    private const string MeUrl = "/api/auth/me";
    private const string UsersUrl = "/api/v1/users";

    public async Task InitializeAsync()
    {
        // Batches for the student account tests (does nothing after the first run).
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AcademicSeeder>().SeedAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static string NewEmail() => $"kc-{Guid.NewGuid():N}@test.local";

    private string AdminKeycloakId => factory.KeycloakAdmin.Find(ApiFactory.AdminEmail)!.Id;

    private HttpClient Admin() => factory.ClientFor(AdminKeycloakId, ApiFactory.AdminEmail);

    private async Task<ApplicationUser> UserAsync(string email)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.Users.AsNoTracking().SingleAsync(u => u.Email == email);
    }

    private static async Task<HttpResponseMessage> GetWithTokenAsync(HttpClient client, string url, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task Admin_access_waits_for_authenticator_enrollment()
    {
        factory.KeycloakAdmin.AdminOtpEnrolled = false;
        try
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await Admin().GetAsync(MeUrl)).StatusCode);
        }
        finally
        {
            factory.KeycloakAdmin.AdminOtpEnrolled = true;
        }
    }

    [Fact]
    public async Task Security_views_require_an_authenticated_admin()
    {
        var email = NewEmail();
        await factory.CreateUserAsync(email, "Student123", Roles.Student);
        var student = factory.ClientFor(Guid.NewGuid().ToString(), email);
        Assert.Equal(HttpStatusCode.Forbidden, (await student.DeleteAsync(
            $"/api/v1/security/sessions/{Guid.NewGuid()}/{Guid.NewGuid()}")).StatusCode);
        foreach (var view in new[] { "sessions", "logins" })
        {
            var url = $"/api/v1/security/{view}";
            Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await student.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Admin().GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Admin().GetAsync(url + "?page=0")).StatusCode);
        }
    }

    [Fact]
    public async Task The_config_tells_the_website_to_use_Keycloak()
    {
        var config = await factory.CreateClient().GetFromJsonAsync<JsonElement>("/api/auth/config");

        Assert.Equal("keycloak", config.GetProperty("mode").GetString());
        Assert.Equal(KeycloakApiFactory.KeycloakUrl, config.GetProperty("keycloakUrl").GetString());
        Assert.Equal(KeycloakApiFactory.Realm, config.GetProperty("realm").GetString());
        Assert.Equal("timetable-web", config.GetProperty("clientId").GetString());
    }

    [Fact]
    public async Task The_seeded_admin_exists_in_Keycloak_and_signs_in_with_their_roles_from_this_database()
    {
        var keycloakAccount = factory.KeycloakAdmin.Find(ApiFactory.AdminEmail);
        Assert.NotNull(keycloakAccount);
        Assert.Equal(keycloakAccount.Id, (await UserAsync(ApiFactory.AdminEmail)).KeycloakId);
        // No password is kept in this database any more.
        Assert.Null((await UserAsync(ApiFactory.AdminEmail)).PasswordHash);

        var me = await Admin().GetFromJsonAsync<JsonElement>(MeUrl);

        Assert.Equal(ApiFactory.AdminEmail, me.GetProperty("email").GetString());
        Assert.Contains(Roles.Admin, me.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal(HttpStatusCode.OK, (await Admin().GetAsync(UsersUrl)).StatusCode);
    }

    [Fact]
    public async Task The_first_sign_in_links_the_account_by_email_and_later_ones_by_the_Keycloak_id()
    {
        var email = NewEmail();
        await factory.CreateUserAsync(email, "Student123", Roles.Student);
        var keycloakId = Guid.NewGuid().ToString();

        var first = await factory.ClientFor(keycloakId, email).GetAsync(MeUrl);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(keycloakId, (await UserAsync(email)).KeycloakId);

        // The email changed in Keycloak: the link still finds the account.
        var later = await factory.ClientFor(keycloakId, "changed@test.local").GetFromJsonAsync<JsonElement>(MeUrl);
        Assert.Equal(email, later.GetProperty("email").GetString());
    }

    [Fact]
    public async Task A_Keycloak_account_cannot_take_over_a_timetable_account_linked_to_another_one()
    {
        var email = NewEmail();
        await factory.CreateUserAsync(email, "Student123", Roles.Student);
        Assert.Equal(HttpStatusCode.OK, (await factory.ClientFor(Guid.NewGuid().ToString(), email).GetAsync(MeUrl)).StatusCode);

        var other = await factory.ClientFor(Guid.NewGuid().ToString(), email).GetAsync(MeUrl);

        Assert.Equal(HttpStatusCode.Unauthorized, other.StatusCode);
    }

    [Fact]
    public async Task A_Keycloak_account_without_a_timetable_account_is_refused()
    {
        var response = await factory.ClientFor(Guid.NewGuid().ToString(), NewEmail()).GetAsync(MeUrl);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Tokens_for_another_audience_issuer_or_key_or_expired_ones_are_refused()
    {
        var client = factory.CreateClient();
        var otherKey = new RsaSecurityKey(RSA.Create(2048)) { KeyId = "test-key" };
        string[] tokens =
        [
            KeycloakApiFactory.Token(AdminKeycloakId, ApiFactory.AdminEmail, audience: "another-app"),
            KeycloakApiFactory.Token(AdminKeycloakId, ApiFactory.AdminEmail, issuer: "http://evil.test/realms/fit-timetable"),
            KeycloakApiFactory.Token(AdminKeycloakId, ApiFactory.AdminEmail, key: otherKey),
            KeycloakApiFactory.Token(AdminKeycloakId, ApiFactory.AdminEmail, expires: DateTime.UtcNow.AddMinutes(-2)),
            // A token from the API's own sign-in is not accepted while Keycloak is enabled.
            TestTokens.Create(subject: AdminKeycloakId),
        ];

        foreach (var token in tokens)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await GetWithTokenAsync(client, MeUrl, token)).StatusCode);
        }
    }

    [Fact]
    public async Task Roles_still_decide_access()
    {
        var email = NewEmail();
        await factory.CreateUserAsync(email, "Student123", Roles.Student);

        var response = await factory.ClientFor(Guid.NewGuid().ToString(), email).GetAsync(UsersUrl);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/auth/login")]
    [InlineData("/api/auth/forgot-password")]
    [InlineData("/api/auth/reset-password")]
    [InlineData("/api/auth/change-password")]
    public async Task The_APIs_own_password_endpoints_are_switched_off(string url)
    {
        var response = await Admin().PostAsJsonAsync(url, new
        {
            email = ApiFactory.AdminEmail,
            password = ApiFactory.AdminPassword,
            token = "x",
            newPassword = "NewPassword123",
            currentPassword = ApiFactory.AdminPassword,
        });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("KEYCLOAK_SIGN_IN", body.GetProperty("code").GetString());
    }

    private static object NewStudent(string email, string password = "Student123") => new
    {
        email,
        fullName = "Nimal Silva",
        password,
        roles = new[] { Roles.Student },
        batchId = SeedIds.For("batch:IT:2024"),
    };

    [Fact]
    public async Task Creating_a_user_creates_the_Keycloak_account_with_a_temporary_password()
    {
        var email = NewEmail();

        var response = await Admin().PostAsJsonAsync(UsersUrl, NewStudent(email));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var keycloakAccount = factory.KeycloakAdmin.Find(email);
        Assert.NotNull(keycloakAccount);
        Assert.True(keycloakAccount.Temporary);
        Assert.Equal("Student123", keycloakAccount.Password);
        Assert.Equal("Nimal Silva", keycloakAccount.FullName);

        var user = await UserAsync(email);
        Assert.Equal(keycloakAccount.Id, user.KeycloakId);
        Assert.Null(user.PasswordHash);

        // The new student signs in through Keycloak and sees their own data.
        var profile = await factory.ClientFor(keycloakAccount.Id, email).GetFromJsonAsync<JsonElement>("/api/v1/student/profile");
        Assert.Equal("Nimal Silva", profile.GetProperty("fullName").GetString());
    }

    [Theory]
    [InlineData(KeycloakUserError.Duplicate, HttpStatusCode.Conflict, "DUPLICATE")]
    [InlineData(KeycloakUserError.InvalidPassword, HttpStatusCode.BadRequest, "VALIDATION")]
    [InlineData(KeycloakUserError.Unavailable, HttpStatusCode.ServiceUnavailable, "KEYCLOAK_UNAVAILABLE")]
    public async Task When_Keycloak_refuses_the_account_none_is_created(
        KeycloakUserError error, HttpStatusCode status, string code)
    {
        var email = NewEmail();
        factory.KeycloakAdmin.NextError = error;

        var response = await Admin().PostAsJsonAsync(UsersUrl, NewStudent(email));

        Assert.Equal(status, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(code, body.GetProperty("code").GetString());
        if (error == KeycloakUserError.InvalidPassword)
        {
            Assert.Contains("minimum length", body.GetProperty("errors").GetProperty("password")[0].GetString());
        }

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await db.Users.AnyAsync(u => u.Email == email));
    }

    [Fact]
    public async Task Deactivating_and_deleting_an_account_does_the_same_in_Keycloak()
    {
        var email = NewEmail();
        (await Admin().PostAsJsonAsync(UsersUrl, NewStudent(email))).EnsureSuccessStatusCode();
        var user = await UserAsync(email);
        var student = factory.ClientFor(user.KeycloakId!, email);
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync(MeUrl)).StatusCode);

        (await Admin().PutAsJsonAsync($"{UsersUrl}/{user.Id}/active", new { active = false })).EnsureSuccessStatusCode();
        Assert.False(factory.KeycloakAdmin.Find(email)!.Enabled);
        // A token Keycloak gave out before is refused too.
        Assert.Equal(HttpStatusCode.Unauthorized, (await student.GetAsync(MeUrl)).StatusCode);

        (await Admin().PutAsJsonAsync($"{UsersUrl}/{user.Id}/active", new { active = true })).EnsureSuccessStatusCode();
        Assert.True(factory.KeycloakAdmin.Find(email)!.Enabled);
        Assert.Equal(HttpStatusCode.OK, (await student.GetAsync(MeUrl)).StatusCode);

        (await Admin().DeleteAsync($"{UsersUrl}/{user.Id}")).EnsureSuccessStatusCode();
        Assert.Null(factory.KeycloakAdmin.Find(email));
    }

    [Fact]
    public async Task When_Keycloak_is_down_the_account_stays_as_it_was()
    {
        var email = NewEmail();
        (await Admin().PostAsJsonAsync(UsersUrl, NewStudent(email))).EnsureSuccessStatusCode();
        var user = await UserAsync(email);
        factory.KeycloakAdmin.NextError = KeycloakUserError.Unavailable;

        var response = await Admin().PutAsJsonAsync($"{UsersUrl}/{user.Id}/active", new { active = false });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.True((await UserAsync(email)).IsActive);
    }
}
