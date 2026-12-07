using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Orbitcart.BuildingBlocks.Auth;

public static class Roles
{
    public const string Admin = "admin";
    public const string Customer = "customer";
}

public static class Policies
{
    public const string Admin = "admin";
}

public static class AuthExtensions
{
    public static WebApplicationBuilder AddJwtAuthentication(this WebApplicationBuilder builder)
    {
        var settings = builder.Services.AddOptions<JwtSettings>()
            .BindConfiguration(JwtSettings.SectionName);

        // Local development only: a fixed, obviously-not-secret key so `dotnet run` works without setup.
        // Any other environment must provide Jwt__SigningKey, or the service refuses to start.
        if (builder.Environment.IsDevelopment())
        {
            settings.PostConfigure(s =>
            {
                if (string.IsNullOrWhiteSpace(s.SigningKey))
                {
                    s.SigningKey = string.Concat(Enumerable.Repeat("orbitcart-local-dev-", 3));
                }
            });
        }

        settings
            .Validate(s => Encoding.UTF8.GetByteCount(s.SigningKey) >= JwtSettings.MinimumKeyBytes,
                $"Jwt:SigningKey must be at least {JwtSettings.MinimumKeyBytes} bytes.")
            .ValidateOnStart();

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        // Configured lazily so tests and environments can supply the key through configuration
        builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtSettings>>((options, jwt) =>
            {
                var s = jwt.Value;
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = s.Issuer,
                    ValidateAudience = true,
                    ValidAudience = s.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = s.CreateSigningKey(),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = OrbitcartClaims.Name,
                    RoleClaimType = OrbitcartClaims.Role,
                };
            });

        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(Policies.Admin, policy => policy.RequireRole(Roles.Admin));

        return builder;
    }
}
