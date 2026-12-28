namespace Timetable.Api.Contracts.Auth;

/// <summary>
/// GET /api/auth/config: how the website signs people in. Mode "local": the API's own sign-in
/// page and passwords. Mode "keycloak": send people to Keycloak at <see cref="KeycloakUrl"/>.
/// </summary>
public sealed record AuthConfigResponse(
    string Mode,
    string? KeycloakUrl,
    string? Realm,
    string? ClientId,
    string? DevTunnelOrigin = null);
