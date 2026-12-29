using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Timetable.Api.Services.Auth;

namespace Timetable.Api.Tests.Infrastructure;

/// <summary>
/// The API with Keycloak enabled, without a Keycloak server: the tests sign their own tokens
/// with <see cref="SigningKey"/> (as Keycloak would), and <see cref="KeycloakAdmin"/> stands in
/// for Keycloak's admin API.
/// </summary>
public sealed class KeycloakApiFactory : ApiFactory
{
    public const string KeycloakUrl = "http://keycloak.test";
    public const string Realm = "fit-timetable";
    public const string Issuer = $"{KeycloakUrl}/realms/{Realm}";
    public const string Audience = "timetable-api";

    public static readonly RsaSecurityKey SigningKey = new(RSA.Create(2048)) { KeyId = "test-key" };

    public FakeKeycloakAdminClient KeycloakAdmin { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.UseSetting("Keycloak:Enabled", "true");
        builder.UseSetting("Keycloak:Url", KeycloakUrl);
        builder.UseSetting("Keycloak:Realm", Realm);
        builder.UseSetting("Keycloak:ApiClientId", Audience);
        builder.UseSetting("Keycloak:RequireHttpsMetadata", "false");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IKeycloakAdminClient>();
            services.AddSingleton<IKeycloakAdminClient>(KeycloakAdmin);

            // Trust the test key instead of downloading Keycloak's keys.
            services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                var configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
                configuration.SigningKeys.Add(SigningKey);
                options.Configuration = configuration;
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
            });
        });
    }

    /// <summary>A Keycloak-style access token.</summary>
    public static string Token(
        string subject,
        string? email,
        string audience = Audience,
        string issuer = Issuer,
        SecurityKey? key = null,
        DateTime? expires = null)
    {
        var claims = new List<Claim> { new("sub", subject) };
        if (email is not null)
        {
            claims.Add(new Claim("email", email));
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = issuer,
            Audience = audience,
            NotBefore = DateTime.UtcNow.AddMinutes(-5),
            Expires = expires ?? DateTime.UtcNow.AddMinutes(5),
            IssuedAt = DateTime.UtcNow.AddMinutes(-5),
            SigningCredentials = new SigningCredentials(key ?? SigningKey, SecurityAlgorithms.RsaSha256),
        });
    }

    /// <summary>A client that sends a Keycloak token for this Keycloak account.</summary>
    public HttpClient ClientFor(string subject, string? email)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", Token(subject, email));
        return client;
    }
}

/// <summary>Keycloak's admin API in memory. Set <see cref="NextError"/> to make the next create fail.</summary>
public sealed class FakeKeycloakAdminClient : IKeycloakAdminClient
{
    public bool AdminOtpEnrolled { get; set; } = true;
    public Task<bool> EnsureAdminOtpAsync(string id, CancellationToken ct) => Task.FromResult(AdminOtpEnrolled);
    public Task<LoginEntry[]> LoginsAsync(int offset, CancellationToken ct) => Task.FromResult(Array.Empty<LoginEntry>());
    public Task<ActiveLogin[]> SessionsAsync(int offset, CancellationToken ct) => Task.FromResult(Array.Empty<ActiveLogin>());
    public Task<bool> EndSessionAsync(Guid userId, Guid sessionId, CancellationToken ct) => Task.FromResult(false);
    public sealed record CreatedUser(string Id, string Email, string FullName, string Password, bool Temporary, bool Enabled = true);

    private readonly ConcurrentDictionary<string, CreatedUser> _users = new(StringComparer.OrdinalIgnoreCase);

    public KeycloakUserError? NextError { get; set; }

    public ConcurrentBag<string> Deleted { get; } = [];

    public CreatedUser? Find(string email) => _users.GetValueOrDefault(email);

    public Task<string> CreateUserAsync(
        string email, string fullName, string password, bool temporaryPassword, CancellationToken ct = default)
    {
        if (NextError is { } error)
        {
            NextError = null;
            throw new KeycloakUserException(error, error switch
            {
                KeycloakUserError.InvalidPassword => "Invalid password: minimum length 8.",
                KeycloakUserError.Duplicate => $"Keycloak already has an account with the email {email}.",
                _ => "Could not reach Keycloak.",
            });
        }

        var user = new CreatedUser(Guid.NewGuid().ToString(), email, fullName, password, temporaryPassword);
        return _users.TryAdd(email, user)
            ? Task.FromResult(user.Id)
            : throw new KeycloakUserException(KeycloakUserError.Duplicate, "Duplicate.");
    }

    public Task<string?> FindUserIdByEmailAsync(string email, CancellationToken ct = default) =>
        Task.FromResult(_users.GetValueOrDefault(email)?.Id);

    public Task SetEnabledAsync(string keycloakId, bool enabled, CancellationToken ct = default)
    {
        if (NextError is { } error)
        {
            NextError = null;
            throw new KeycloakUserException(error, "Could not reach Keycloak.");
        }

        foreach (var (email, user) in _users)
        {
            if (user.Id == keycloakId)
            {
                _users[email] = user with { Enabled = enabled };
            }
        }
        return Task.CompletedTask;
    }

    public Task DeleteUserAsync(string keycloakId, CancellationToken ct = default)
    {
        Deleted.Add(keycloakId);
        foreach (var (email, user) in _users)
        {
            if (user.Id == keycloakId)
            {
                _users.TryRemove(email, out _);
            }
        }
        return Task.CompletedTask;
    }
}
