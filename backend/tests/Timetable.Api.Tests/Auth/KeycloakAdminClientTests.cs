using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Timetable.Api.Services.Auth;

namespace Timetable.Api.Tests.Auth;

/// <summary>The calls to Keycloak's admin API, against recorded Keycloak answers.</summary>
public class KeycloakAdminClientTests
{
    private const string Base = "http://keycloak.test";

    private sealed class FakeKeycloak(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        /// <summary>The last request body (the client disposes the request after sending it).</summary>
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return (request.RequestUri!.AbsolutePath.EndsWith("/token", StringComparison.Ordinal)
                ? Json(HttpStatusCode.OK, """{"access_token":"service-token","expires_in":300}""")
                : answer(request));
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static (KeycloakAdminClient Client, FakeKeycloak Keycloak) Create(Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        var keycloak = new FakeKeycloak(answer);
        var options = Options.Create(new KeycloakOptions
        {
            Enabled = true,
            Url = "http://localhost:8180",
            InternalUrl = Base,
            ApiClientSecret = "secret",
        });
        var client = new KeycloakAdminClient(
            new HttpClient(keycloak), options, TimeProvider.System, NullLogger<KeycloakAdminClient>.Instance);
        return (client, keycloak);
    }

    [Fact]
    public async Task Creates_an_account_through_the_internal_address_and_returns_its_id()
    {
        var (client, keycloak) = Create(_ =>
        {
            var created = new HttpResponseMessage(HttpStatusCode.Created);
            created.Headers.Location = new Uri($"{Base}/admin/realms/fit-timetable/users/0f8e-id");
            return created;
        });

        var id = await client.CreateUserAsync("a@test.local", "Kamal Perera", "Secret123", temporaryPassword: true);

        Assert.Equal("0f8e-id", id);
        var create = keycloak.Requests.Last();
        Assert.Equal($"{Base}/admin/realms/fit-timetable/users", create.RequestUri!.ToString());
        Assert.Equal("Bearer service-token", create.Headers.Authorization!.ToString());
        var body = keycloak.LastBody!;
        Assert.Contains("\"emailVerified\":false", body);
        Assert.Contains("\"firstName\":\"Kamal\"", body);
        Assert.Contains("\"lastName\":\"Perera\"", body);
        Assert.Contains("\"temporary\":true", body);
    }

    [Fact]
    public async Task Otp_enrollment_preserves_existing_actions()
    {
        var (client, fake) = Create(request => request.Method == HttpMethod.Get
            ? Json(HttpStatusCode.OK, """{"totp":false,"requiredActions":["UPDATE_PASSWORD"]}""")
            : new HttpResponseMessage(HttpStatusCode.NoContent));
        Assert.False(await client.EnsureAdminOtpAsync("a", default));
        Assert.Contains("CONFIGURE_TOTP", fake.LastBody!);
        Assert.Contains("UPDATE_PASSWORD", fake.LastBody!);
    }

    [Fact]
    public async Task Enrolled_admin_is_not_prompted_to_enroll_again()
    {
        var (client, fake) = Create(_ => Json(HttpStatusCode.OK, """{"totp":true}"""));
        Assert.True(await client.EnsureAdminOtpAsync("a", default));
        Assert.DoesNotContain(fake.Requests, request => request.Method == HttpMethod.Put);
    }

    [Fact]
    public async Task Only_timetable_sessions_can_be_ended()
    {
        var id = Guid.NewGuid();
        var (client, fake) = Create(request => request.Method == HttpMethod.Get
            ? Json(HttpStatusCode.OK, $$$"""[{"id":"{{{id}}}","clients":{"web":"timetable-web"}}]""")
            : new HttpResponseMessage(HttpStatusCode.NoContent));
        Assert.False(await client.EndSessionAsync(Guid.NewGuid(), Guid.NewGuid(), default));
        Assert.True(await client.EndSessionAsync(Guid.NewGuid(), id, default));
        Assert.Single(fake.Requests, request => request.Method == HttpMethod.Delete);
    }

    [Fact]
    public async Task Reuses_the_service_account_token()
    {
        var (client, keycloak) = Create(_ => Json(HttpStatusCode.OK, "[]"));

        await client.FindUserIdByEmailAsync("a@test.local");
        await client.FindUserIdByEmailAsync("b@test.local");

        Assert.Single(keycloak.Requests, r => r.RequestUri!.AbsolutePath.EndsWith("/token", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Reports_a_taken_email_and_a_weak_password()
    {
        var (taken, _) = Create(_ => Json(HttpStatusCode.Conflict, """{"errorMessage":"User exists with same email"}"""));
        var duplicate = await Assert.ThrowsAsync<KeycloakUserException>(() =>
            taken.CreateUserAsync("a@test.local", "A", "Secret123", true));
        Assert.Equal(KeycloakUserError.Duplicate, duplicate.Error);

        var (weak, _) = Create(_ => Json(HttpStatusCode.BadRequest,
            """{"error":"invalidPasswordMinLengthMessage","error_description":"Invalid password: minimum length 8."}"""));
        var invalid = await Assert.ThrowsAsync<KeycloakUserException>(() =>
            weak.CreateUserAsync("a@test.local", "A", "short", true));
        Assert.Equal(KeycloakUserError.InvalidPassword, invalid.Error);
        Assert.Equal("Invalid password: minimum length 8.", invalid.Message);
    }

    [Fact]
    public async Task Finds_an_account_by_its_exact_email()
    {
        var (client, keycloak) = Create(_ => Json(HttpStatusCode.OK,
            """[{"id":"id-1","email":"a@test.local"},{"id":"id-2","email":"aa@test.local"}]"""));

        Assert.Equal("id-1", await client.FindUserIdByEmailAsync("A@test.local"));
        Assert.Contains("exact=true", keycloak.Requests.Last().RequestUri!.Query);
    }

    [Fact]
    public async Task Says_Keycloak_is_unavailable_without_the_client_secret()
    {
        var keycloak = new FakeKeycloak(_ => Json(HttpStatusCode.OK, "[]"));
        var client = new KeycloakAdminClient(new HttpClient(keycloak),
            Options.Create(new KeycloakOptions { Enabled = true, Url = Base }),
            TimeProvider.System, NullLogger<KeycloakAdminClient>.Instance);

        var error = await Assert.ThrowsAsync<KeycloakUserException>(() => client.FindUserIdByEmailAsync("a@test.local"));

        Assert.Equal(KeycloakUserError.Unavailable, error.Error);
        Assert.Empty(keycloak.Requests);
    }

    [Fact]
    public async Task Switches_an_account_off_and_keeps_the_rest_of_it()
    {
        var (client, keycloak) = Create(_ => Json(HttpStatusCode.OK,
            """{"id":"id-1","email":"a@test.local","firstName":"Kamal","enabled":true}"""));

        await client.SetEnabledAsync("id-1", enabled: false);

        var save = keycloak.Requests.Last();
        Assert.Equal(HttpMethod.Put, save.Method);
        Assert.Equal($"{Base}/admin/realms/fit-timetable/users/id-1", save.RequestUri!.ToString());
        Assert.Contains("\"enabled\":false", keycloak.LastBody);
        Assert.Contains("\"firstName\":\"Kamal\"", keycloak.LastBody);
    }
}
