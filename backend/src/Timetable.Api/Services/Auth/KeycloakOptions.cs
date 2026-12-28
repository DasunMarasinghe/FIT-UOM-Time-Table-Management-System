namespace Timetable.Api.Services.Auth;

/// <summary>
/// The "Keycloak" settings. With Enabled = true, Keycloak signs people in and keeps their passwords;
/// the API only accepts Keycloak's tokens. With Enabled = false the API signs people in itself
/// (ASP.NET Identity + its own JWTs), as before.
/// </summary>
public sealed class KeycloakOptions
{
    public const string Section = "Keycloak";

    public bool Enabled { get; set; }

    public string? DevTunnelOrigin { get; set; }

    /// <summary>Keycloak's address as the browser sees it, e.g. http://localhost:8180. Tokens name it as issuer.</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// Optional: the address the API itself uses, when it differs from <see cref="Url"/>
    /// (in Docker the API reaches Keycloak as http://keycloak:8080).
    /// </summary>
    public string? InternalUrl { get; set; }

    public string Realm { get; set; } = "fit-timetable";

    /// <summary>The website's public client: it sends people to Keycloak's sign-in page.</summary>
    public string WebClientId { get; set; } = "timetable-web";

    /// <summary>The API's client: tokens must name it as audience; its service account creates users.</summary>
    public string ApiClientId { get; set; } = "timetable-api";

    /// <summary>The API client's secret, from user-secrets or .env. Needed to create users in Keycloak.</summary>
    public string? ApiClientSecret { get; set; }

    /// <summary>False only for http://localhost during development.</summary>
    public bool RequireHttpsMetadata { get; set; } = true;

    /// <summary>The issuer every token must have, e.g. http://localhost:8180/realms/fit-timetable.</summary>
    public string Authority => $"{Url.TrimEnd('/')}/realms/{Realm}";

    /// <summary>Where the API reads Keycloak's signing keys and admin API from.</summary>
    public string BackchannelUrl => (string.IsNullOrWhiteSpace(InternalUrl) ? Url : InternalUrl).TrimEnd('/');
}
