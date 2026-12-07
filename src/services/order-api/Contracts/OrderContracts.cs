using System.ComponentModel.DataAnnotations;
using Orbitcart.Order.Api.Domain;

namespace Orbitcart.Order.Api.Contracts;

public sealed record AddressDto
{
    [Required, MaxLength(200)]
    public string RecipientName { get; init; } = string.Empty;

    [Required, MaxLength(200)]
    public string Line1 { get; init; } = string.Empty;

    [MaxLength(200)]
    public string? Line2 { get; init; }

    [Required, MaxLength(100)]
    public string City { get; init; } = string.Empty;

    [Required, MaxLength(100)]
    public string State { get; init; } = string.Empty;

    [Required, MaxLength(20)]
    public string PostalCode { get; init; } = string.Empty;

    [Required, RegularExpression("^[A-Za-z]{2}$", ErrorMessage = "Country must be a 2-letter ISO code.")]
    public string Country { get; init; } = string.Empty;

    public ShippingAddress ToDomain() => new()
    {
        RecipientName = RecipientName.Trim(),
        Line1 = Line1.Trim(),
        Line2 = string.IsNullOrWhiteSpace(Line2) ? null : Line2.Trim(),
        City = City.Trim(),
        State = State.Trim(),
        PostalCode = PostalCode.Trim(),
        Country = Country.ToUpperInvariant(),
    };

    public static AddressDto From(ShippingAddress a) => new()
    {
        RecipientName = a.RecipientName, Line1 = a.Line1, Line2 = a.Line2, City = a.City,
        State = a.State, PostalCode = a.PostalCode, Country = a.Country,
    };
}

public sealed record CheckoutRequest
{
    [Required]
    public AddressDto? ShippingAddress { get; init; }

    /// <summary>Token from the payment provider (simulated: tok_visa succeeds, tok_declined fails).</summary>
    [Required, MaxLength(100)]
    public string PaymentToken { get; init; } = string.Empty;
}

public sealed record CancelOrderRequest
{
    [MaxLength(200)]
    public string? Reason { get; init; }
}

public sealed record UpdateOrderStatusRequest
{
    public OrderStatus Status { get; init; }
}

public sealed record OrderLineResponse(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity, decimal LineTotal);

public sealed record StatusChangeResponse(OrderStatus? From, OrderStatus To, string? Reason, DateTime ChangedAtUtc);

public sealed record OrderResponse(
    Guid Id, string OrderNumber, Guid CustomerId, OrderStatus Status,
    decimal Subtotal, decimal ShippingFee, decimal Total, string Currency,
    AddressDto ShippingAddress, Guid? PaymentId, Guid? ShipmentId, string? FailureReason,
    DateTime CreatedAtUtc, DateTime UpdatedAtUtc,
    IReadOnlyList<OrderLineResponse> Lines, IReadOnlyList<StatusChangeResponse> History)
{
    public static OrderResponse From(Domain.Order o) =>
        new(o.Id, o.OrderNumber, o.CustomerId, o.Status, o.Subtotal, o.ShippingFee, o.Total, o.Currency,
            AddressDto.From(o.ShippingAddress), o.PaymentId, o.ShipmentId, o.FailureReason, o.CreatedAtUtc, o.UpdatedAtUtc,
            o.Lines.Select(l => new OrderLineResponse(l.ProductId, l.ProductName, l.UnitPrice, l.Quantity, l.LineTotal)).ToList(),
            o.History.OrderBy(h => h.ChangedAtUtc).Select(h => new StatusChangeResponse(h.FromStatus, h.ToStatus, h.Reason, h.ChangedAtUtc)).ToList());
}

public sealed record OrderSummaryResponse(Guid Id, string OrderNumber, OrderStatus Status, decimal Total, string Currency, int ItemCount, DateTime CreatedAtUtc);
