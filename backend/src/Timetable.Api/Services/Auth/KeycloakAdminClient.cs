using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Timetable.Api.Services.Auth;

/// <summary>Creates and finds accounts in Keycloak, where passwords are kept when Keycloak is enabled.</summary>
public interface IKeycloakAdminClient
{
    Task<bool> EnsureAdminOtpAsync(string id, CancellationToken ct);
    Task<LoginEntry[]> LoginsAsync(int offset, CancellationToken ct);
    Task<ActiveLogin[]> SessionsAsync(int offset, CancellationToken ct);
    Task<bool> EndSessionAsync(Guid userId, Guid sessionId, CancellationToken ct);
    /// <summary>
    /// Creates an account and returns its Keycloak id. A temporary password must be changed at the
    /// first sign-in. Throws <see cref="KeycloakUserException"/> for a taken email or a weak password.
    /// </summary>
    Task<string> CreateUserAsync(string email, string fullName, string password, bool temporaryPassword, CancellationToken ct = default);

    /// <summary>The Keycloak id of the account with this email, or null.</summary>
    Task<string?> FindUserIdByEmailAsync(string email, CancellationToken ct = default);

    Task DeleteUserAsync(string keycloakId, CancellationToken ct = default);

    /// <summary>Lets an account sign in, or stops it. The account and its password are kept.</summary>
    Task SetEnabledAsync(string keycloakId, bool enabled, CancellationToken ct = default);
}

public enum KeycloakUserError
{
    /// <summary>Keycloak already has an account with this email.</summary>
    Duplicate,

    /// <summary>The password breaks the realm's password policy.</summary>
    InvalidPassword,

    /// <summary>Keycloak could not be reached, or refused the API's service account.</summary>
    Unavailable,
}

public sealed class KeycloakUserException(KeycloakUserError error, string message) : Exception(message)
{
    public KeycloakUserError Error { get; } = error;
}

/// <summary>
/// Calls Keycloak's admin REST API with the API client's service account (client credentials).
/// The service account manages users and reads client sessions and sign-in events (see keycloak/realm/).
/// </summary>
public sealed partial class KeycloakAdminClient(
    HttpClient http,
    IOptions<KeycloakOptions> options,
    TimeProvider time,
    ILogger<KeycloakAdminClient> logger) : IKeycloakAdminClient
{
    /// <summary>Fetch a new service-account token this long before the old one expires.</summary>
    private static readonly TimeSpan TokenRefreshMargin = TimeSpan.FromSeconds(30);

    private readonly KeycloakOptions _options = options.Value;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string? _token;
    private DateTimeOffset _tokenExpiresAt;

    private string UsersUrl => $"{_options.BackchannelUrl}/admin/realms/{_options.Realm}/users";

    public async Task<string> CreateUserAsync(
        string email, string fullName, string password, bool temporaryPassword, CancellationToken ct = default)
    {
        var (firstName, lastName) = SplitName(fullName);
        var body = new
        {
            username = email,
            email,
            firstName,
            lastName,
            enabled = true,
            // Only the built-in development fixtures have no mailbox.
            emailVerified = !temporaryPassword && email.EndsWith("@uom.example", StringComparison.OrdinalIgnoreCase),
            credentials = new[] { new { type = "password", value = password, temporary = temporaryPassword } },
        };

        using var response = await SendAsync(HttpMethod.Post, UsersUrl, body, ct);

        if (response.StatusCode == HttpStatusCode.Created)
        {
            // Location: .../users/{id}
            var location = response.Headers.Location?.ToString();
            var id = location?[(location.LastIndexOf('/') + 1)..];
            return string.IsNullOrEmpty(id)
                ? throw new KeycloakUserException(KeycloakUserError.Unavailable, "Keycloak did not return the new account's id.")
                : id;
        }

        var error = await ReadErrorAsync(response, ct);
        throw response.StatusCode switch
        {
            HttpStatusCode.Conflict => new KeycloakUserException(KeycloakUserError.Duplicate,
                $"Keycloak already has an account with the email {email}."),
            HttpStatusCode.BadRequest when error.IsPasswordError => new KeycloakUserException(
                KeycloakUserError.InvalidPassword, error.Message ?? "The password does not meet the password rules."),
            _ => Unavailable(response.StatusCode, error.Message),
        };
    }

    public async Task<string?> FindUserIdByEmailAsync(string email, CancellationToken ct = default)
    {
        var url = $"{UsersUrl}?email={Uri.EscapeDataString(email)}&exact=true&briefRepresentation=true";
        using var response = await SendAsync(HttpMethod.Get, url, body: null, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw Unavailable(response.StatusCode, (await ReadErrorAsync(response, ct)).Message);
        }

        var users = await response.Content.ReadFromJsonAsync<List<KeycloakUser>>(ct) ?? [];
        return users.FirstOrDefault(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase))?.Id;
    }

    public async Task DeleteUserAsync(string keycloakId, CancellationToken ct = default)
    {
        using var response = await SendAsync(HttpMethod.Delete, $"{UsersUrl}/{Uri.EscapeDataString(keycloakId)}", body: null, ct);
        if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound)
        {
            throw Unavailable(response.StatusCode, (await ReadErrorAsync(response, ct)).Message);
        }
    }

    public async Task SetEnabledAsync(string keycloakId, bool enabled, CancellationToken ct = default)
    {
        var url = $"{UsersUrl}/{Uri.EscapeDataString(keycloakId)}";

        // Send the whole account back with one field changed, so Keycloak keeps everything else.
        using var found = await SendAsync(HttpMethod.Get, url, body: null, ct);
        if (!found.IsSuccessStatusCode)
        {
            throw Unavailable(found.StatusCode, (await ReadErrorAsync(found, ct)).Message);
        }

        var account = await found.Content.ReadFromJsonAsync<JsonObject>(ct)
                      ?? throw new KeycloakUserException(KeycloakUserError.Unavailable, "Keycloak sent an empty account.");
        account["enabled"] = enabled;

        using var saved = await SendAsync(HttpMethod.Put, url, account, ct);
        if (!saved.IsSuccessStatusCode)
        {
            throw Unavailable(saved.StatusCode, (await ReadErrorAsync(saved, ct)).Message);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body, CancellationToken ct)
    {
        var token = await GetTokenAsync(ct);
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        try
        {
            return await http.SendAsync(request, ct);
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Could not reach Keycloak at {Url}.", _options.BackchannelUrl);
            throw new KeycloakUserException(KeycloakUserError.Unavailable, "Could not reach Keycloak.");
        }
    }

    private async Task<string> GetTokenAsync(CancellationToken ct)
    {
        await _tokenLock.WaitAsync(ct);
        try
        {
            if (_token is not null && time.GetUtcNow() < _tokenExpiresAt - TokenRefreshMargin)
            {
                return _token;
            }

            if (string.IsNullOrWhiteSpace(_options.ApiClientSecret))
            {
                throw new KeycloakUserException(KeycloakUserError.Unavailable,
                    "Keycloak:ApiClientSecret is not set, so the API cannot manage Keycloak accounts.");
            }

            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = _options.ApiClientId,
                ["client_secret"] = _options.ApiClientSecret,
            });

            HttpResponseMessage response;
            try
            {
                response = await http.PostAsync(
                    $"{_options.BackchannelUrl}/realms/{_options.Realm}/protocol/openid-connect/token", form, ct);
            }
            catch (HttpRequestException ex)
            {
                logger.LogError(ex, "Could not reach Keycloak at {Url}.", _options.BackchannelUrl);
                throw new KeycloakUserException(KeycloakUserError.Unavailable, "Could not reach Keycloak.");
            }

            using (response)
            {
                if (!response.IsSuccessStatusCode)
                {
                    throw Unavailable(response.StatusCode, (await ReadErrorAsync(response, ct)).Message);
                }

                var token = await response.Content.ReadFromJsonAsync<TokenResponse>(ct)
                            ?? throw new KeycloakUserException(KeycloakUserError.Unavailable, "Keycloak sent an empty token.");
                _token = token.AccessToken;
                _tokenExpiresAt = time.GetUtcNow().AddSeconds(token.ExpiresIn);
                return _token;
            }
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private KeycloakUserException Unavailable(HttpStatusCode status, string? message)
    {
        logger.LogError("Keycloak answered {Status}: {Message}", (int)status, message);
        return new KeycloakUserException(KeycloakUserError.Unavailable,
            $"Keycloak refused the request ({(int)status}).");
    }

    private static async Task<KeycloakError> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var error = await response.Content.ReadFromJsonAsync<KeycloakErrorBody>(ct);
            // Password policy errors: {"error":"invalidPasswordMinLengthMessage","error_description":"Invalid password: ..."}
            var code = error?.Error ?? string.Empty;
            return new KeycloakError(
                error?.ErrorDescription ?? error?.ErrorMessage ?? error?.Error,
                code.StartsWith("invalidPassword", StringComparison.Ordinal));
        }
        catch (JsonException)
        {
            return new KeycloakError(null, false);
        }
    }

    /// <summary>Keycloak keeps a first and a last name; ours is one field.</summary>
    internal static (string First, string Last) SplitName(string fullName)
    {
        var name = fullName.Trim();
        var space = name.LastIndexOf(' ');
        return space < 0 ? (name, string.Empty) : (name[..space], name[(space + 1)..]);
    }

    private sealed record KeycloakError(string? Message, bool IsPasswordError);

    private sealed record KeycloakUser(
        [property: JsonPropertyName("id")] string Id,
        [property: JsonPropertyName("email")] string? Email);

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);

    private sealed record KeycloakErrorBody(
        [property: JsonPropertyName("error")] string? Error,
        [property: JsonPropertyName("error_description")] string? ErrorDescription,
        [property: JsonPropertyName("errorMessage")] string? ErrorMessage);
}
