using Microsoft.AspNetCore.Builder;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Orbitcart.BuildingBlocks.Data;

public static class DatabaseExtensions
{
    /// <summary>
    /// Registers the service's own DbContext (database-per-service) plus a readiness check.
    /// Provider: SQL Server via ConnectionStrings:Default; tests switch to EF InMemory with Database:Provider=InMemory.
    /// </summary>
    public static WebApplicationBuilder AddServiceDatabase<TContext>(this WebApplicationBuilder builder)
        where TContext : DbContext
    {
        builder.Services.AddDbContext<TContext>((provider, options) =>
        {
            var config = provider.GetRequiredService<IConfiguration>();

            if (string.Equals(config["Database:Provider"], "InMemory", StringComparison.OrdinalIgnoreCase))
            {
                options
                    .UseInMemoryDatabase(config["Database:Name"] ?? typeof(TContext).Name)
                    .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning));
                return;
            }

            var connectionString = config.GetConnectionString("Default");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException("ConnectionStrings:Default is not configured.");
            }

            // The password is supplied separately (env var Database__Password / user-secrets / Kubernetes secret),
            // so connection strings in appsettings never contain a secret.
            var sql = new SqlConnectionStringBuilder(connectionString);
            var password = config["Database:Password"];
            if (!string.IsNullOrEmpty(password))
            {
                sql.Password = password;
            }

            options.UseSqlServer(sql.ConnectionString, o => o.EnableRetryOnFailure(maxRetryCount: 5));
        });

        builder.Services.AddHealthChecks()
            .AddDbContextCheck<TContext>("database", tags: [ServiceDefaults.ReadyTag]);

        return builder;
    }

    /// <summary>
    /// Applies EF Core migrations when asked to:
    /// <list type="bullet">
    /// <item><c>Database:MigrateOnly=true</c> → migrate and exit (Kubernetes migration Job). Returns true.</item>
    /// <item><c>Database:MigrateOnStartup=true</c> → migrate, then keep running (local development).</item>
    /// </list>
    /// </summary>
    public static async Task<bool> MigrateDatabaseAsync<TContext>(this WebApplication app)
        where TContext : DbContext
    {
        var migrateOnly = app.Configuration.GetValue<bool>("Database:MigrateOnly");
        if (!migrateOnly && !app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            return false;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Orbitcart.Database");

        if (db.Database.IsRelational())
        {
            logger.LogInformation("Applying EF Core migrations for {DbContext}", typeof(TContext).Name);
            await db.Database.MigrateAsync();
            logger.LogInformation("Database is up to date");
        }
        else
        {
            await db.Database.EnsureCreatedAsync();
        }

        return migrateOnly;
    }
}
