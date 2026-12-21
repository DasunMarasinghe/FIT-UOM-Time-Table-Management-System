using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Timetable.Api.Domain.Identity;

namespace Timetable.Api.Services.Auth;

public class TokenService(IConfiguration configuration)
{
    /// <summary>Used when Jwt:ExpiryMinutes is not configured.</summary>
    private const int DefaultExpiryMinutes = 60;

    public (string Token, DateTime ExpiresAt) CreateToken(
        ApplicationUser user,
        IList<string> roles)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new(JwtRegisteredClaimNames.Name, user.FullName),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
        };

        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var signingKey = new SymmetricSecurityKey(
            Convert.FromBase64String(configuration["Jwt:Key"]!));

        var expiresAt = DateTime.UtcNow.AddMinutes(
            configuration.GetValue("Jwt:ExpiryMinutes", DefaultExpiryMinutes));

        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = configuration["Jwt:Issuer"],
            Audience = configuration["Jwt:Audience"],
            Expires = expiresAt,
            SigningCredentials = new SigningCredentials(
                signingKey,
                SecurityAlgorithms.HmacSha256),
        };

        var token = new JsonWebTokenHandler().CreateToken(descriptor);

        return (token, expiresAt);
    }
}
