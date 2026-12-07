using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Orbitcart.BuildingBlocks.Auth;
using Orbitcart.Identity.Api.Contracts;
using Orbitcart.Identity.Api.Domain;

namespace Orbitcart.Identity.Api.Tokens;

public sealed class TokenService(IOptions<JwtSettings> options)
{
    private readonly JsonWebTokenHandler _handler = new();

    /// <summary>Creates a signed access token and a new refresh token (the caller persists the refresh token).</summary>
    public (TokenResponse Response, RefreshToken RefreshToken) Issue(User user, DateTime now)
    {
        var settings = options.Value;
        var expires = now.AddMinutes(settings.AccessTokenMinutes);

        var accessToken = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            SigningCredentials = new SigningCredentials(settings.CreateSigningKey(), SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [OrbitcartClaims.Subject] = user.Id.ToString(),
                [OrbitcartClaims.Email] = user.Email,
                [OrbitcartClaims.Name] = user.DisplayName,
                [OrbitcartClaims.Role] = user.Role,
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString(),
            },
        });

        var rawRefreshToken = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(64));
        var refreshToken = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = Hash(rawRefreshToken),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddDays(settings.RefreshTokenDays),
        };

        var response = new TokenResponse(accessToken, "Bearer", settings.AccessTokenMinutes * 60, rawRefreshToken);
        return (response, refreshToken);
    }

    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
