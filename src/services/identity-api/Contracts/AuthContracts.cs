using System.ComponentModel.DataAnnotations;
using Orbitcart.Identity.Api.Domain;

namespace Orbitcart.Identity.Api.Contracts;

public sealed record RegisterRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public string Email { get; init; } = string.Empty;

    [Required, MinLength(8), MaxLength(128)]
    [RegularExpression(@"^(?=.*[A-Za-z])(?=.*\d).+$", ErrorMessage = "Password must contain at least one letter and one digit.")]
    public string Password { get; init; } = string.Empty;

    [Required, MaxLength(100)]
    public string DisplayName { get; init; } = string.Empty;
}

public sealed record LoginRequest
{
    [Required, EmailAddress]
    public string Email { get; init; } = string.Empty;

    [Required]
    public string Password { get; init; } = string.Empty;
}

public sealed record RefreshRequest
{
    [Required]
    public string RefreshToken { get; init; } = string.Empty;
}

public sealed record TokenResponse(string AccessToken, string TokenType, int ExpiresIn, string RefreshToken);

public sealed record UserResponse(Guid Id, string Email, string DisplayName, string Role, DateTime CreatedAtUtc, DateTime? LastLoginAtUtc)
{
    public static UserResponse From(User user) =>
        new(user.Id, user.Email, user.DisplayName, user.Role, user.CreatedAtUtc, user.LastLoginAtUtc);
}
