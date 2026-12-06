namespace Timetable.Api.Common.RateLimiting;

/// <summary>Names of the rate-limit policies set up in Program.cs.</summary>
public static class RateLimitPolicies
{
    /// <summary>Sign-in attempts per client address (RateLimiting:LoginsPerMinute, default 10).</summary>
    public const string Login = "login";
}
