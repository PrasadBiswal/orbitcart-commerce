using System.Net;

namespace Orbitcart.Cart.Api.Clients;

/// <summary>The parts of catalog-api's product that cart-api needs.</summary>
public sealed record ProductInfo(Guid Id, string Name, bool IsActive);

/// <summary>The parts of pricing-api's effective price that cart-api needs.</summary>
public sealed record PriceInfo(Guid ProductId, decimal FinalPrice, string Currency);

public interface ICatalogClient
{
    /// <returns>null when the product does not exist or is not for sale.</returns>
    Task<ProductInfo?> GetProductAsync(Guid productId, CancellationToken ct);
}

public interface IPricingClient
{
    /// <returns>null when the product has no price.</returns>
    Task<PriceInfo?> GetPriceAsync(Guid productId, CancellationToken ct);
}

public sealed class CatalogClient(HttpClient http) : ICatalogClient
{
    public async Task<ProductInfo?> GetProductAsync(Guid productId, CancellationToken ct)
    {
        using var response = await http.GetAsync($"/api/products/{productId}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var product = await response.Content.ReadFromJsonAsync<ProductInfo>(ct);
        return product is { IsActive: true } ? product : null;
    }
}

public sealed class PricingClient(HttpClient http) : IPricingClient
{
    public async Task<PriceInfo?> GetPriceAsync(Guid productId, CancellationToken ct)
    {
        using var response = await http.GetAsync($"/api/prices/{productId}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<PriceInfo>(ct);
    }
}
