namespace Orbitcart.Pricing.Api.Domain;

/// <summary>Base price of a product (one row per product).</summary>
public sealed class Price
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "AUD";
    public DateTime UpdatedAtUtc { get; set; }
}

/// <summary>Percentage discount for one product, or for every product when ProductId is null.</summary>
public sealed class Discount
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public Guid? ProductId { get; set; }
    public decimal Percentage { get; set; }
    public DateTime StartsAtUtc { get; set; }
    public DateTime EndsAtUtc { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }

    public bool AppliesTo(Guid productId, DateTime now) =>
        IsActive && StartsAtUtc <= now && EndsAtUtc > now && (ProductId is null || ProductId == productId);
}

public sealed record EffectivePrice(Guid ProductId, decimal BasePrice, decimal DiscountPercent, string? DiscountName, decimal FinalPrice, string Currency);

public static class PriceCalculator
{
    /// <summary>The single best applicable discount wins (discounts do not stack). Rounded half away from zero to cents.</summary>
    public static EffectivePrice Calculate(Price price, IEnumerable<Discount> discounts, DateTime now)
    {
        var best = discounts
            .Where(d => d.AppliesTo(price.ProductId, now))
            .OrderByDescending(d => d.Percentage)
            .FirstOrDefault();

        var percent = best?.Percentage ?? 0m;
        var final = Math.Round(price.Amount * (1 - percent / 100m), 2, MidpointRounding.AwayFromZero);
        return new EffectivePrice(price.ProductId, price.Amount, percent, best?.Name, final, price.Currency);
    }
}
