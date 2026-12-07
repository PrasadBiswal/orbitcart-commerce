using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Orbitcart.Testing;

/// <summary>
/// Hosts a service in memory with an isolated EF InMemory database and a test JWT key.
/// Override <see cref="ConfigureTestServices"/> to replace HTTP clients to other services with fakes.
/// </summary>
public class ServiceApiFactory<TProgram> : WebApplicationFactory<TProgram>
    where TProgram : class
{
    private readonly string _databaseName = $"tests-{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Database:Provider", "InMemory");
        builder.UseSetting("Database:Name", _databaseName);
        builder.UseSetting("Jwt:SigningKey", TestTokens.SigningKey);
        builder.ConfigureTestServices(ConfigureTestServices);
    }

    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }

    public HttpClient CreateClientAs(Guid userId, string role = "customer", string? email = null, string? name = null)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new("Bearer", TestTokens.Create(userId, role, email ?? $"{userId:N}@test.local", name ?? "Test User"));
        return client;
    }

    public HttpClient CreateAdminClient() => CreateClientAs(Guid.NewGuid(), "admin", "admin@test.local", "Admin");

    /// <summary>Runs code against the service's DbContext (seed data / assert persisted state).</summary>
    public async Task WithDbAsync<TContext>(Func<TContext, Task> action)
        where TContext : notnull
    {
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<TContext>());
    }
}
