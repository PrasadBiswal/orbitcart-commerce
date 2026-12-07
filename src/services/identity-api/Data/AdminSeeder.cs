using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Auth;
using Orbitcart.Identity.Api.Domain;

namespace Orbitcart.Identity.Api.Data;

public static class AdminSeeder
{
    /// <summary>Creates the first admin from Seed:AdminEmail / Seed:AdminPassword (secrets), if both are set.</summary>
    public static async Task SeedAdminAsync(this WebApplication app)
    {
        var email = app.Configuration["Seed:AdminEmail"];
        var password = app.Configuration["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var normalized = User.Normalize(email);
        if (await db.Users.AnyAsync(u => u.NormalizedEmail == normalized))
        {
            return;
        }

        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var admin = new User
        {
            Email = email.Trim(),
            NormalizedEmail = normalized,
            DisplayName = "Administrator",
            Role = Roles.Admin,
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime,
        };
        admin.PasswordHash = hasher.HashPassword(admin, password);

        db.Users.Add(admin);
        await db.SaveChangesAsync();
        app.Logger.LogInformation("Seeded admin user {AdminId}", admin.Id);
    }
}
