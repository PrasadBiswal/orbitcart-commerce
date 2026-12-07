using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

namespace Orbitcart.BuildingBlocks;

public static class ServiceClientExtensions
{
    /// <summary>
    /// Registers a typed HTTP client for another Orbitcart service. The base URL comes from
    /// configuration key <c>Services:{serviceName}</c> (e.g. Services__Catalog=http://catalog-api:8080).
    /// Adds token forwarding plus timeouts, circuit breaker and retries (retries only for safe methods,
    /// so a POST such as "charge payment" is never sent twice by the client).
    /// </summary>
    public static IHttpClientBuilder AddServiceClient<TClient, TImplementation>(this IServiceCollection services, string serviceName)
        where TClient : class
        where TImplementation : class, TClient
    {
        var builder = services
            .AddHttpClient<TClient, TImplementation>((provider, client) =>
            {
                var url = provider.GetRequiredService<IConfiguration>()[$"Services:{serviceName}"];
                if (string.IsNullOrWhiteSpace(url))
                {
                    throw new InvalidOperationException($"Configuration 'Services:{serviceName}' is not set.");
                }

                client.BaseAddress = new Uri(url);
            })
            .AddHttpMessageHandler<ForwardAuthorizationHandler>();

        builder.AddStandardResilienceHandler(options => options.Retry.DisableForUnsafeHttpMethods());
        return builder;
    }
}
