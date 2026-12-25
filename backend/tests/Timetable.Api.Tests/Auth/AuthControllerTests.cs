using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Timetable.Api.Contracts.Auth;
using Timetable.Api.Data;
using Timetable.Api.Data.Seed;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Tests.Auth;

public class AuthControllerTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string LoginUrl = "/api/auth/login";
    private const string MeUrl = "/api/auth/me";

    private readonly HttpClient _client = factory.CreateClient();

    private Task<HttpResponseMessage> LoginAsync(string email, string password) =>
        _client.PostAsJsonAsync(LoginUrl, new { email, password });

    private async Task<HttpResponseMessage> GetMeAsync(string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, MeUrl);

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await _client.SendAsync(request);
    }

    [Fact]
    public async Task The_config_tells_the_website_to_use_its_own_sign_in()
    {
        var config = await _client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/auth/config");

        Assert.Equal("local", config.GetProperty("mode").GetString());
    }

    private async Task<AuthResponse> LoginAsAdminAsync()
    {
        var response = await LoginAsync(ApiFactory.AdminEmail, ApiFactory.AdminPassword);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
    }

    // ---------- Login ----------

    [Fact]
    public async Task Login_WithCorrectCredentials_ReturnsTokenAndUser()
    {
        var auth = await LoginAsAdminAsync();

        Assert.False(string.IsNullOrWhiteSpace(auth.Token));
        Assert.Equal(ApiFactory.AdminEmail, auth.User.Email);
        Assert.Equal("System Administrator", auth.User.FullName);
        Assert.Equal([Roles.Admin], auth.User.Roles);

        // ExpiryMinutes is 60 in the test settings.
        var minutesLeft = (auth.ExpiresAt - DateTime.UtcNow).TotalMinutes;
        Assert.InRange(minutesLeft, 58, 61);
    }

    [Fact]
    public async Task Login_IgnoresEmailCaseAndSurroundingSpaces()
    {
        var response = await LoginAsync(
            $"  {ApiFactory.AdminEmail.ToUpperInvariant()}  ",
            ApiFactory.AdminPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Login_WithWrongPassword_Returns401()
    {
        var response = await LoginAsync(ApiFactory.AdminEmail, "WrongPass123");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_UnknownEmailAndWrongPassword_GiveIdenticalResponses()
    {
        var wrongPassword = await LoginAsync(ApiFactory.AdminEmail, "WrongPass123");
        var unknownEmail = await LoginAsync("nobody@test.local", "WrongPass123");

        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal(wrongPassword.StatusCode, unknownEmail.StatusCode);
        Assert.Equal(
            await wrongPassword.Content.ReadAsStringAsync(),
            await unknownEmail.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("", "SomePass123")]
    [InlineData("admin@test.local", "")]
    [InlineData("not-an-email", "SomePass123")]
    public async Task Login_WithInvalidInput_Returns400(string email, string password)
    {
        var response = await LoginAsync(email, password);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_AfterFiveWrongPasswords_LocksTheAccount()
    {
        // Separate user so the admin used by other tests is not locked.
        const string email = "lockout@test.local";
        const string password = "Lockout123";
        await factory.CreateUserAsync(email, password, Roles.Student);

        for (var i = 0; i < 5; i++)
        {
            await LoginAsync(email, "WrongPass123");
        }

        var response = await LoginAsync(email, password);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_SuccessResetsFailedAttemptCount()
    {
        const string email = "reset@test.local";
        const string password = "Reset1234";
        await factory.CreateUserAsync(email, password, Roles.Lecturer);

        for (var i = 0; i < 4; i++)
        {
            await LoginAsync(email, "WrongPass123");
        }

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, password)).StatusCode);

        // Four more failures must not lock it, because the count restarted.
        for (var i = 0; i < 4; i++)
        {
            await LoginAsync(email, "WrongPass123");
        }

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, password)).StatusCode);
    }

    // ---------- Token contents ----------

    [Fact]
    public async Task Token_ContainsExpectedClaims()
    {
        var auth = await LoginAsAdminAsync();
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(auth.Token);

        Assert.Equal(ApiFactory.Issuer, jwt.Issuer);
        Assert.Contains(ApiFactory.Audience, jwt.Audiences);
        Assert.Equal(auth.User.Id, jwt.Subject);
        Assert.Equal(ApiFactory.AdminEmail, jwt.GetClaim(JwtRegisteredClaimNames.Email).Value);
        Assert.Equal("HS256", jwt.Alg);
        Assert.Contains(jwt.Claims, c => c.Type == ClaimTypes.Role && c.Value == Roles.Admin);
    }

    // ---------- /me ----------

    [Fact]
    public async Task Me_WithValidToken_ReturnsCurrentUser()
    {
        var auth = await LoginAsAdminAsync();

        var response = await GetMeAsync(auth.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var user = await response.Content.ReadFromJsonAsync<UserResponse>();
        Assert.Equal(auth.User.Id, user!.Id);
        Assert.Equal(ApiFactory.AdminEmail, user.Email);
    }

    [Fact]
    public async Task Me_WithoutToken_Returns401()
    {
        var response = await GetMeAsync(null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithTamperedToken_Returns401()
    {
        var auth = await LoginAsAdminAsync();
        var parts = auth.Token.Split('.');
        var signature = parts[2];
        parts[2] = (signature[0] == 'A' ? 'B' : 'A') + signature[1..];

        var response = await GetMeAsync(string.Join('.', parts));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithTokenSignedByAnotherKey_Returns401()
    {
        var auth = await LoginAsAdminAsync();
        var token = TestTokens.Create(key: TestTokens.RandomKey(), subject: auth.User.Id);

        var response = await GetMeAsync(token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithWrongIssuer_Returns401()
    {
        var auth = await LoginAsAdminAsync();
        var token = TestTokens.Create(issuer: "Someone.Else", subject: auth.User.Id);

        var response = await GetMeAsync(token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithWrongAudience_Returns401()
    {
        var auth = await LoginAsAdminAsync();
        var token = TestTokens.Create(audience: "Another.Client", subject: auth.User.Id);

        var response = await GetMeAsync(token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithExpiredToken_Returns401()
    {
        var auth = await LoginAsAdminAsync();
        var token = TestTokens.Create(
            notBefore: DateTime.UtcNow.AddMinutes(-20),
            expires: DateTime.UtcNow.AddMinutes(-5),
            subject: auth.User.Id);

        var response = await GetMeAsync(token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithValidTokenForDeletedUser_Returns401()
    {
        var token = TestTokens.Create(subject: "user-id-that-does-not-exist");

        var response = await GetMeAsync(token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    // ---------- Seeding ----------

    [Fact]
    public async Task Seeder_CreatesAllRoles()
    {
        using var scope = factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

        foreach (var role in Roles.All)
        {
            Assert.True(await roleManager.RoleExistsAsync(role), $"Role '{role}' is missing.");
        }
    }

    [Fact]
    public async Task Seeder_RunningTwice_DoesNotFail()
    {
        await DbSeeder.SeedAsync(factory.Services);

        Assert.Equal(HttpStatusCode.OK,
            (await LoginAsync(ApiFactory.AdminEmail, ApiFactory.AdminPassword)).StatusCode);
    }
}
