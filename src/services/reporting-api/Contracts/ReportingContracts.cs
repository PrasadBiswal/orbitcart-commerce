using System.ComponentModel.DataAnnotations;
using Orbitcart.BuildingBlocks.Validation;

namespace Orbitcart.Reporting.Api.Contracts;

/// <summary>Event published by order-api when a payment succeeds.</summary>
public sealed record OrderPaidEvent
{
    [NotEmptyGuid]
    public Guid OrderId { get; init; }

    [Required, MaxLength(30)]
    public string OrderNumber { get; init; } = string.Empty;

    [NotEmptyGuid]
    public Guid CustomerId { get; init; }

    public DateTime OrderedAtUtc { get; init; }

    [Range(typeof(decimal), "0", "10000000")]
    public decimal Total { get; init; }

    [Required, RegularExpression("^[A-Za-z]{3}$")]
    public string Currency { get; init; } = "AUD";

    [Required, MinLength(1)]
    public List<OrderPaidLine> Lines { get; init; } = [];
}

public sealed record OrderPaidLine
{
    [NotEmptyGuid]
    public Guid ProductId { get; init; }

    [Required, MaxLength(200)]
    public string ProductName { get; init; } = string.Empty;

    [Range(1, 10000)]
    public int Quantity { get; init; }

    [Range(typeof(decimal), "0", "10000000")]
    public decimal LineTotal { get; init; }
}

public sealed record OrderCancelledEvent
{
    [NotEmptyGuid]
    public Guid OrderId { get; init; }
}

public sealed record DailySales(DateOnly Date, int Orders, int Items, decimal Revenue);

public sealed record TopProduct(Guid ProductId, string ProductName, int Quantity, decimal Revenue);

public sealed record SalesSummary(DateOnly From, DateOnly To, int Orders, int CancelledOrders, decimal Revenue, decimal AverageOrderValue);
