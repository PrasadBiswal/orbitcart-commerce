using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Orbitcart.BuildingBlocks.Auth;

/// <summary>Bound from the "Jwt" configuration section. identity-api signs tokens, every service validates them.</summary>
public sealed class JwtSettings
{
    public const string SectionName = "Jwt";
    public const int MinimumKeyBytes = 32;

    public string Issuer { get; set; } = "orbitcart-identity";
    public string Audience { get; set; } = "orbitcart";

    /// <summary>Symmetric HS256 key. Comes from a secret (env var / Secrets Manager), never from Git.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 60;
    public int RefreshTokenDays { get; set; } = 7;

    public SymmetricSecurityKey CreateSigningKey() => new(Encoding.UTF8.GetBytes(SigningKey));
}
