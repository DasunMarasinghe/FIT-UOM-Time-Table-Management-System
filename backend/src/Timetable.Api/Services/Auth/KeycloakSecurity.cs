using System.Net;
using System.Text.Json.Nodes;

namespace Timetable.Api.Services.Auth;

public sealed record LoginEntry(long Time, string? Username, string? IpAddress, bool Success, string? Error);
public sealed record ActiveLogin(Guid Id, Guid UserId, string Username, string? IpAddress, long Start, long LastAccess);

public sealed partial class KeycloakAdminClient
{
    private string RealmUrl => $"{_options.BackchannelUrl}/admin/realms/{_options.Realm}";

    private async Task<JsonNode> ReadAsync(string url, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Get, url, null, ct);
        if (!response.IsSuccessStatusCode) throw Unavailable(response.StatusCode, null);
        return await response.Content.ReadFromJsonAsync<JsonNode>(ct)
            ?? throw Unavailable(response.StatusCode, "Empty response");
    }

    // The realm's browser flow challenges configured OTP credentials. Do not grant
    // admin access while enrollment is pending, including after credential removal.
    public async Task<bool> EnsureAdminOtpAsync(string id, CancellationToken ct)
    {
        var url = $"{UsersUrl}/{Uri.EscapeDataString(id)}";
        var user = await ReadAsync(url, ct);
        var actions = user["requiredActions"]?.AsArray() ?? new JsonArray();
        if (actions.Any(a => a?.ToString() == "CONFIGURE_TOTP")) return false;
        if (user["totp"]?.GetValue<bool>() == true) return true;
        actions.Add("CONFIGURE_TOTP");
        using var saved = await SendAsync(HttpMethod.Put, url, new { requiredActions = actions }, ct);
        if (!saved.IsSuccessStatusCode) throw Unavailable(saved.StatusCode, null);
        return false;
    }

    public async Task<LoginEntry[]> LoginsAsync(int offset, CancellationToken ct)
    {
        var client = Uri.EscapeDataString(_options.WebClientId);
        var events = await ReadAsync($"{RealmUrl}/events?client={client}&type=LOGIN&type=LOGIN_ERROR&first={offset}&max=11", ct);
        return events.AsArray().OfType<JsonObject>().Select(e => new LoginEntry(
            e["time"]!.GetValue<long>(), e["details"]?["username"]?.ToString(),
            e["ipAddress"]?.ToString(), e["type"]?.ToString() == "LOGIN", e["error"]?.ToString())).ToArray();
    }

    public async Task<ActiveLogin[]> SessionsAsync(int offset, CancellationToken ct)
    {
        var clients = await ReadAsync($"{RealmUrl}/clients?clientId={Uri.EscapeDataString(_options.WebClientId)}", ct);
        var client = clients.AsArray().OfType<JsonObject>().SingleOrDefault(c => c["clientId"]?.ToString() == _options.WebClientId);
        if (client is null) throw Unavailable(HttpStatusCode.NotFound, "Website client missing");
        var sessions = await ReadAsync($"{RealmUrl}/clients/{client["id"]}/user-sessions?first={offset}&max=11", ct);
        return sessions.AsArray().OfType<JsonObject>().Select(s => new ActiveLogin(
            Guid.Parse(s["id"]!.ToString()), Guid.Parse(s["userId"]!.ToString()), s["username"]!.ToString(),
            s["ipAddress"]?.ToString(), s["start"]!.GetValue<long>(), s["lastAccess"]!.GetValue<long>())).ToArray();
    }

    public async Task<bool> EndSessionAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        var sessions = await ReadAsync($"{UsersUrl}/{userId}/sessions", ct);
        if (!sessions.AsArray().OfType<JsonObject>().Any(s =>
            s["id"]?.ToString() == sessionId.ToString() &&
            s["clients"]?.AsObject().Any(c => c.Value?.ToString() == _options.WebClientId) == true))
            return false;
        using var response = await SendAsync(HttpMethod.Delete, $"{RealmUrl}/sessions/{sessionId}", null, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return false;
        if (!response.IsSuccessStatusCode) throw Unavailable(response.StatusCode, null);
        return true;
    }
}
