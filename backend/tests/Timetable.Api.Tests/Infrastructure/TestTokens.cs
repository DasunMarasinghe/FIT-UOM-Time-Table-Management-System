using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Timetable.Api.Tests.Infrastructure;

/// <summary>Builds hand-made tokens to check that the API rejects bad ones.</summary>
public static class TestTokens
{
    public static string Create(
        string? key = null,
        string issuer = ApiFactory.Issuer,
        string audience = ApiFactory.Audience,
        DateTime? notBefore = null,
        DateTime? expires = null,
        string subject = "some-user-id")
    {
        var signingKey = new SymmetricSecurityKey(
            Convert.FromBase64String(key ?? ApiFactory.JwtKey));

        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sub, subject)]),
            Issuer = issuer,
            Audience = audience,
            NotBefore = notBefore ?? DateTime.UtcNow.AddMinutes(-1),
            Expires = expires ?? DateTime.UtcNow.AddMinutes(30),
            SigningCredentials = new SigningCredentials(
                signingKey,
                SecurityAlgorithms.HmacSha256),
        };

        return new JsonWebTokenHandler().CreateToken(descriptor);
    }

    public static string RandomKey() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
}
