using System.Security.Claims;

namespace Orbitcart.BuildingBlocks.Auth;

/// <summary>Claim names used in Orbitcart access tokens (short JWT names, inbound mapping disabled).</summary>
public static class OrbitcartClaims
{
    public const string Subject = "sub";
    public const string Email = "email";
    public const string Name = "name";
    public const string Role = "role";
}

public static class ClaimsPrincipalExtensions
{
    public static Guid GetUserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(OrbitcartClaims.Subject), out var id)
            ? id
            : throw new InvalidOperationException("The access token has no valid 'sub' claim.");

    public static string? GetEmail(this ClaimsPrincipal user) => user.FindFirstValue(OrbitcartClaims.Email);

    public static string? GetDisplayName(this ClaimsPrincipal user) => user.FindFirstValue(OrbitcartClaims.Name);

    public static bool IsAdmin(this ClaimsPrincipal user) => user.IsInRole(Roles.Admin);

    /// <summary>True when the caller owns the resource or is an admin.</summary>
    public static bool CanAccess(this ClaimsPrincipal user, Guid ownerId) => user.IsAdmin() || user.GetUserId() == ownerId;
}
