using System.ComponentModel.DataAnnotations;
using Orbitcart.BuildingBlocks.Validation;
using Orbitcart.Cart.Api.Domain;

namespace Orbitcart.Cart.Api.Contracts;

public sealed record AddItemRequest
{
    [NotEmptyGuid]
    public Guid ProductId { get; init; }

    [Range(1, Domain.Cart.MaxQuantityPerItem)]
    public int Quantity { get; init; } = 1;
}

public sealed record UpdateItemRequest
{
    /// <summary>0 removes the item.</summary>
    [Range(0, Domain.Cart.MaxQuantityPerItem)]
    public int Quantity { get; init; }
}

public sealed record CartItemResponse(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity, decimal LineTotal);

public sealed record CartResponse(Guid CustomerId, IReadOnlyList<CartItemResponse> Items, int ItemCount, decimal Subtotal, string Currency, DateTime? UpdatedAtUtc)
{
    public static CartResponse Empty(Guid customerId) => new(customerId, [], 0, 0m, "AUD", null);

    public static CartResponse From(Domain.Cart cart) =>
        new(cart.CustomerId,
            cart.Items.OrderBy(i => i.ProductName)
                .Select(i => new CartItemResponse(i.ProductId, i.ProductName, i.UnitPrice, i.Quantity, i.LineTotal))
                .ToList(),
            cart.ItemCount, cart.Subtotal, cart.Currency, cart.UpdatedAtUtc);
}
