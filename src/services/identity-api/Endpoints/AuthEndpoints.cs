using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Auth;
using Orbitcart.BuildingBlocks.Paging;
using Orbitcart.BuildingBlocks.Validation;
using Orbitcart.Identity.Api.Contracts;
using Orbitcart.Identity.Api.Data;
using Orbitcart.Identity.Api.Domain;
using Orbitcart.Identity.Api.Tokens;

namespace Orbitcart.Identity.Api.Endpoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").WithTags("Auth");
        auth.MapPost("/register", Register).WithValidation<RegisterRequest>();
        auth.MapPost("/login", Login).WithValidation<LoginRequest>();
        auth.MapPost("/refresh", Refresh).WithValidation<RefreshRequest>();
        auth.MapPost("/logout", Logout).WithValidation<RefreshRequest>().RequireAuthorization();
        return app;
    }

    public static IEndpointRouteBuilder MapUserEndpoints(this IEndpointRouteBuilder app)
    {
        var users = app.MapGroup("/api/users").WithTags("Users").RequireAuthorization();
        users.MapGet("/me", Me);
        users.MapGet("/", List).RequireAuthorization(Policies.Admin);
        return app;
    }

    private static async Task<Results<Created<UserResponse>, ProblemHttpResult>> Register(
        RegisterRequest request, IdentityDbContext db, IPasswordHasher<User> hasher, TimeProvider clock, CancellationToken ct)
    {
        var normalized = User.Normalize(request.Email);
        if (await db.Users.AnyAsync(u => u.NormalizedEmail == normalized, ct))
        {
            return EmailTaken();
        }

        var user = new User
        {
            Email = request.Email.Trim(),
            NormalizedEmail = normalized,
            DisplayName = request.DisplayName.Trim(),
            Role = Roles.Customer,
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime,
        };
        user.PasswordHash = hasher.HashPassword(user, request.Password);
        db.Users.Add(user);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return EmailTaken(); // lost a race on the unique email index
        }

        return TypedResults.Created("/api/users/me", UserResponse.From(user));
    }

    private static async Task<Results<Ok<TokenResponse>, ProblemHttpResult>> Login(
        LoginRequest request, IdentityDbContext db, IPasswordHasher<User> hasher, TokenService tokens, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var normalized = User.Normalize(request.Email);
        var user = await db.Users.SingleOrDefaultAsync(u => u.NormalizedEmail == normalized, ct);
        if (user is null)
        {
            return InvalidCredentials();
        }

        if (user.IsLockedOut(now))
        {
            return TypedResults.Problem("Account is temporarily locked after too many failed logins. Try again later.",
                statusCode: StatusCodes.Status423Locked);
        }

        var verification = hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
        {
            user.RegisterFailedLogin(now);
            await db.SaveChangesAsync(ct);
            return InvalidCredentials();
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = hasher.HashPassword(user, request.Password);
        }

        user.RegisterSuccessfulLogin(now);
        var (response, refreshToken) = tokens.Issue(user, now);
        db.RefreshTokens.Add(refreshToken);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(response);
    }

    private static async Task<Results<Ok<TokenResponse>, ProblemHttpResult>> Refresh(
        RefreshRequest request, IdentityDbContext db, TokenService tokens, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var hash = TokenService.Hash(request.RefreshToken);
        var stored = await db.RefreshTokens.Include(t => t.User).SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored?.User is null)
        {
            return InvalidRefreshToken();
        }

        if (stored.RevokedAtUtc is not null)
        {
            // A revoked token was replayed: assume theft and revoke every active token of this user
            var active = await db.RefreshTokens
                .Where(t => t.UserId == stored.UserId && t.RevokedAtUtc == null)
                .ToListAsync(ct);
            active.ForEach(t => t.RevokedAtUtc = now);
            await db.SaveChangesAsync(ct);
            return InvalidRefreshToken();
        }

        if (!stored.IsActive(now))
        {
            return InvalidRefreshToken();
        }

        // Rotation: every refresh token can be used exactly once
        var (response, replacement) = tokens.Issue(stored.User, now);
        stored.RevokedAtUtc = now;
        stored.ReplacedByTokenHash = replacement.TokenHash;
        db.RefreshTokens.Add(replacement);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(response);
    }

    private static async Task<NoContent> Logout(
        RefreshRequest request, ClaimsPrincipal principal, IdentityDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var userId = principal.GetUserId();
        var hash = TokenService.Hash(request.RefreshToken);
        var stored = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash && t.UserId == userId, ct);
        if (stored is { RevokedAtUtc: null })
        {
            stored.RevokedAtUtc = clock.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<UserResponse>, NotFound>> Me(ClaimsPrincipal principal, IdentityDbContext db, CancellationToken ct)
    {
        var userId = principal.GetUserId();
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, ct);
        return user is null ? TypedResults.NotFound() : TypedResults.Ok(UserResponse.From(user));
    }

    private static async Task<Ok<PagedResult<UserResponse>>> List(IdentityDbContext db, int? page, int? pageSize, CancellationToken ct)
    {
        var result = await db.Users.AsNoTracking()
            .OrderBy(u => u.Email)
            .Select(u => new UserResponse(u.Id, u.Email, u.DisplayName, u.Role, u.CreatedAtUtc, u.LastLoginAtUtc))
            .ToPagedResultAsync(PageRequest.From(page, pageSize), ct);
        return TypedResults.Ok(result);
    }

    private static ProblemHttpResult EmailTaken() =>
        TypedResults.Problem("An account with this email already exists.", statusCode: StatusCodes.Status409Conflict);

    // Same message for unknown email and wrong password, so attackers cannot enumerate accounts
    private static ProblemHttpResult InvalidCredentials() =>
        TypedResults.Problem("Invalid email or password.", statusCode: StatusCodes.Status401Unauthorized);

    private static ProblemHttpResult InvalidRefreshToken() =>
        TypedResults.Problem("The refresh token is invalid or expired.", statusCode: StatusCodes.Status401Unauthorized);
}
