using System.ComponentModel.DataAnnotations;
using Orbitcart.Pricing.Api.Domain;

namespace Orbitcart.Pricing.Api.Contracts;

public sealed record SetPriceRequest
{
    [Range(typeof(decimal), "0.01", "1000000")]
    public decimal Amount { get; init; }

    [Required, RegularExpression("^[A-Za-z]{3}$", ErrorMessage = "Currency must be a 3-letter ISO code.")]
    public string Currency { get; init; } = "AUD";
}

public sealed record PriceQueryRequest
{
    [Required, MinLength(1), MaxLength(100)]
    public List<Guid> ProductIds { get; init; } = [];
}

public sealed record CreateDiscountRequest : IValidatableObject
{
    [Required, MaxLength(100)]
    public string Name { get; init; } = string.Empty;

    /// <summary>Null = applies to every product (site-wide sale).</summary>
    public Guid? ProductId { get; init; }

    [Range(typeof(decimal), "0.01", "90")]
    public decimal Percentage { get; init; }

    public DateTime StartsAtUtc { get; init; }
    public DateTime EndsAtUtc { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (EndsAtUtc <= StartsAtUtc)
        {
            yield return new ValidationResult("EndsAtUtc must be after StartsAtUtc.", [nameof(EndsAtUtc)]);
        }
    }
}

public sealed record DiscountResponse(Guid Id, string Name, Guid? ProductId, decimal Percentage, DateTime StartsAtUtc, DateTime EndsAtUtc, bool IsActive)
{
    public static DiscountResponse From(Discount d) => new(d.Id, d.Name, d.ProductId, d.Percentage, d.StartsAtUtc, d.EndsAtUtc, d.IsActive);
}
