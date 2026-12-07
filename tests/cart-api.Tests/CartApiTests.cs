using Microsoft.Extensions.DependencyInjection;
using Orbitcart.Cart.Api.Clients;
using Orbitcart.Cart.Api.Contracts;

namespace Orbitcart.Cart.Api.Tests;

/// <summary>In-memory stand-ins for catalog-api and pricing-api.</summary>
public sealed class FakeCatalogAndPricing : ICatalogClient, IPricingClient
{
    public Dictionary<Guid, ProductInfo> Products { get; } = [];
    public Dictionary<Guid, PriceInfo> Prices { get; } = [];

    public Task<ProductInfo?> GetProductAsync(Guid productId, CancellationToken ct) =>
        Task.FromResult(Products.TryGetValue(productId, out var p) && p.IsActive ? p : null);

    public Task<PriceInfo?> GetPriceAsync(Guid productId, CancellationToken ct) =>
        Task.FromResult(Prices.GetValueOrDefault(productId));

    public Guid AddProduct(string name, decimal price, string currency = "AUD")
    {
        var id = Guid.NewGuid();
        Products[id] = new ProductInfo(id, name, true);
        Prices[id] = new PriceInfo(id, price, currency);
        return id;
    }
}

public sealed class CartApiFactory : ServiceApiFactory<Program>
{
    public FakeCatalogAndPricing Upstream { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.AddSingleton<ICatalogClient>(Upstream);
        services.AddSingleton<IPricingClient>(Upstream);
    }
}

public sealed class CartApiTests(CartApiFactory factory) : IClassFixture<CartApiFactory>
{
    private readonly HttpClient _client = factory.CreateClientAs(Guid.NewGuid());

    private Task<HttpResponseMessage> AddAsync(Guid productId, int quantity = 1) =>
        _client.PostJsonAsync("/api/cart/items", new { productId, quantity });

    [Fact]
    public async Task New_customer_gets_an_empty_cart()
    {
        var cart = await (await _client.GetAsync("/api/cart")).ReadAsAsync<CartResponse>();
        Assert.Empty(cart.Items);
        Assert.Equal(0m, cart.Subtotal);
    }

    [Fact]
    public async Task Adding_items_snapshots_price_and_merges_quantities()
    {
        var kettle = factory.Upstream.AddProduct("Kettle", 25.50m);
        var toaster = factory.Upstream.AddProduct("Toaster", 40m);

        await AddAsync(kettle, 2);
        await AddAsync(toaster);
        var cart = await (await AddAsync(kettle)).ReadAsAsync<CartResponse>();

        Assert.Equal(2, cart.Items.Count);
        Assert.Equal(3, cart.Items.Single(i => i.ProductId == kettle).Quantity);
        Assert.Equal(4, cart.ItemCount);
        Assert.Equal(116.50m, cart.Subtotal);
    }

    [Fact]
    public async Task Unknown_product_returns_404_and_unpriced_product_returns_409()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await AddAsync(Guid.NewGuid())).StatusCode);

        var unpriced = factory.Upstream.AddProduct("No price", 1m);
        factory.Upstream.Prices.Remove(unpriced);
        Assert.Equal(HttpStatusCode.Conflict, (await AddAsync(unpriced)).StatusCode);
    }

    [Fact]
    public async Task Update_to_zero_removes_item_and_clear_empties_cart()
    {
        var a = factory.Upstream.AddProduct("A", 10m);
        var b = factory.Upstream.AddProduct("B", 20m);
        await AddAsync(a);
        await AddAsync(b);

        var updated = await (await _client.PutJsonAsync($"/api/cart/items/{a}", new { quantity = 0 })).ReadAsAsync<CartResponse>();
        Assert.Single(updated.Items);

        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync("/api/cart")).StatusCode);
        Assert.Empty((await (await _client.GetAsync("/api/cart")).ReadAsAsync<CartResponse>()).Items);
    }

    [Fact]
    public async Task Quantity_limit_and_validation_are_enforced()
    {
        var product = factory.Upstream.AddProduct("Bulk", 1m);
        Assert.Equal(HttpStatusCode.BadRequest, (await AddAsync(product, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await AddAsync(product, 99)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await AddAsync(product, 1)).StatusCode);
    }

    [Fact]
    public async Task Carts_are_private_to_each_customer()
    {
        var product = factory.Upstream.AddProduct("Mine", 5m);
        await AddAsync(product);

        var other = await (await factory.CreateClientAs(Guid.NewGuid()).GetAsync("/api/cart")).ReadAsAsync<CartResponse>();
        Assert.Empty(other.Items);
    }
}
