using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Area.Api.Endpoints;
using Area.Infrastructure.Entities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Area.Api.Auth;

/// <summary>Token settings, from the "Jwt" section (Jwt__Secret in the environment).</summary>
public sealed class JwtOptions
{
    public const string Section = "Jwt";

    /// <summary>At least 32 bytes. Empty: random key, so a restart logs everyone out.</summary>
    public string? Secret { get; set; }

    public string Issuer { get; set; } = "area";

    public string Audience { get; set; } = "area";

    /// <summary>No refresh token yet, so a token lasts one day.</summary>
    public int LifetimeMinutes { get; set; } = 24 * 60;
}

/// <summary>Issues the signed JWT returned by POST /auth/login.</summary>
public sealed class TokenService(JwtOptions options, SymmetricSecurityKey key)
{
    private readonly JsonWebTokenHandler _handler = new();

    public SymmetricSecurityKey Key => key;

    public TokenResponse Issue(User user, DateTimeOffset now)
    {
        var expiresAt = now.AddMinutes(options.LifetimeMinutes);
        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,

            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email),
            ]),
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
        });
        return new TokenResponse(token, expiresAt);
    }

    /// <summary>HMAC key from the secret, or a random one when none is set.</summary>
    public static SymmetricSecurityKey CreateKey(string? secret)
    {
        if (string.IsNullOrWhiteSpace(secret))
        {
            return new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32));
        }

        var bytes = Encoding.UTF8.GetBytes(secret);
        if (bytes.Length < 32)
        {
            // A short HMAC key can be brute-forced.
            throw new InvalidOperationException("Jwt:Secret must be at least 32 bytes long.");
        }
        return new SymmetricSecurityKey(bytes);
    }
}
