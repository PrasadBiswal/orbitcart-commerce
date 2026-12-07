namespace Orbitcart.Cart.Api.Domain;

/// <summary>One cart per customer. Items keep a snapshot of name and price taken when they were added or updated.</summary>
public sealed class Cart
{
    public const int MaxQuantityPerItem = 99;
    public const int MaxItems = 50;

    public Guid Id { get; set; }
    public Guid CustomerId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<CartItem> Items { get; } = [];

    public decimal Subtotal => Items.Sum(i => i.LineTotal);
    public int ItemCount => Items.Sum(i => i.Quantity);
    public string Currency => Items.FirstOrDefault()?.Currency ?? "AUD";
}

public sealed class CartItem
{
    public Guid Id { get; set; }
    public Guid CartId { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public string Currency { get; set; } = "AUD";
    public int Quantity { get; set; }

    public decimal LineTotal => UnitPrice * Quantity;
}
