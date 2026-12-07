using Orbitcart.Pricing.Api.Domain;

namespace Orbitcart.Pricing.Api.Tests;

public sealed class PriceCalculatorTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid ProductId = Guid.NewGuid();

    private static Discount Discount(decimal percent, Guid? productId = null, bool active = true, int startsInDays = -1, int endsInDays = 1) => new()
    {
        Name = $"{percent}% off",
        ProductId = productId,
        Percentage = percent,
        IsActive = active,
        StartsAtUtc = Now.AddDays(startsInDays),
        EndsAtUtc = Now.AddDays(endsInDays),
    };

    [Fact]
    public void No_discount_returns_base_price()
    {
        var result = PriceCalculator.Calculate(new Price { ProductId = ProductId, Amount = 49.99m }, [], Now);
        Assert.Equal(49.99m, result.FinalPrice);
        Assert.Equal(0m, result.DiscountPercent);
    }

    [Fact]
    public void Best_discount_wins_and_discounts_do_not_stack()
    {
        var result = PriceCalculator.Calculate(
            new Price { ProductId = ProductId, Amount = 100m },
            [Discount(10, ProductId), Discount(25), Discount(15, ProductId)],
            Now);

        Assert.Equal(25m, result.DiscountPercent);
        Assert.Equal(75m, result.FinalPrice);
    }

    [Fact]
    public void Inactive_expired_future_and_other_product_discounts_are_ignored()
    {
        var result = PriceCalculator.Calculate(
            new Price { ProductId = ProductId, Amount = 100m },
            [Discount(50, active: false), Discount(40, endsInDays: -1, startsInDays: -2), Discount(30, startsInDays: 1, endsInDays: 2), Discount(20, Guid.NewGuid())],
            Now);

        Assert.Equal(100m, result.FinalPrice);
    }

    [Fact]
    public void Final_price_is_rounded_to_cents()
    {
        var result = PriceCalculator.Calculate(new Price { ProductId = ProductId, Amount = 19.99m }, [Discount(15)], Now);
        Assert.Equal(16.99m, result.FinalPrice); // 16.9915 → 16.99
    }
}

public sealed class PricingApiTests(ServiceApiFactory<Program> factory) : IClassFixture<ServiceApiFactory<Program>>
{
    private readonly HttpClient _admin = factory.CreateAdminClient();

    [Fact]
    public async Task Unknown_product_price_returns_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClient().GetAsync($"/api/prices/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Admin_sets_price_and_discount_is_applied_to_public_price()
    {
        var productId = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await _admin.PutJsonAsync($"/api/prices/{productId}", new { amount = 80m, currency = "aud" })).StatusCode);

        var discount = await _admin.PostJsonAsync("/api/discounts", new
        {
            name = "Summer sale",
            productId,
            percentage = 25m,
            startsAtUtc = DateTime.UtcNow.AddHours(-1),
            endsAtUtc = DateTime.UtcNow.AddDays(7),
        });
        Assert.Equal(HttpStatusCode.Created, discount.StatusCode);

        var price = await (await factory.CreateClient().GetAsync($"/api/prices/{productId}")).ReadAsAsync<EffectivePrice>();
        Assert.Equal(60m, price.FinalPrice);
        Assert.Equal("AUD", price.Currency);
        Assert.Equal("Summer sale", price.DiscountName);
    }

    [Fact]
    public async Task Query_returns_prices_for_known_products_only()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        await _admin.PutJsonAsync($"/api/prices/{a}", new { amount = 10m, currency = "AUD" });
        await _admin.PutJsonAsync($"/api/prices/{b}", new { amount = 20m, currency = "AUD" });

        var prices = await (await factory.CreateClient().PostJsonAsync("/api/prices/query", new { productIds = new[] { a, b, Guid.NewGuid() } }))
            .ReadAsAsync<List<EffectivePrice>>();

        Assert.Equal(2, prices.Count);
    }

    [Fact]
    public async Task Discount_window_must_be_valid_and_price_positive()
    {
        var badWindow = await _admin.PostJsonAsync("/api/discounts", new
        {
            name = "Broken",
            percentage = 10m,
            startsAtUtc = DateTime.UtcNow,
            endsAtUtc = DateTime.UtcNow.AddDays(-1),
        });
        Assert.Equal(HttpStatusCode.BadRequest, badWindow.StatusCode);

        var badPrice = await _admin.PutJsonAsync($"/api/prices/{Guid.NewGuid()}", new { amount = 0m, currency = "AUD" });
        Assert.Equal(HttpStatusCode.BadRequest, badPrice.StatusCode);
    }

    [Fact]
    public async Task Customers_cannot_change_prices()
    {
        var response = await factory.CreateClientAs(Guid.NewGuid()).PutJsonAsync($"/api/prices/{Guid.NewGuid()}", new { amount = 1m, currency = "AUD" });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
