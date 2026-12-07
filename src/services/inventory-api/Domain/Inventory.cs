namespace Orbitcart.Inventory.Api.Domain;

/// <summary>Stock of one product. Available = OnHand - Reserved.</summary>
public sealed class StockItem
{
    public Guid ProductId { get; set; }
    public int OnHand { get; set; }
    public int Reserved { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    /// <summary>Optimistic concurrency: two checkouts racing for the last item cannot both win.</summary>
    public byte[] RowVersion { get; set; } = [];

    public int Available => OnHand - Reserved;
}

public enum ReservationStatus
{
    Active,
    Committed,
    Released,
}

/// <summary>Stock held for an order between checkout and payment. Expires if never committed.</summary>
public sealed class Reservation
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public ReservationStatus Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public List<ReservationLine> Lines { get; } = [];

    /// <summary>Payment succeeded: the reserved units leave the warehouse.</summary>
    public void Commit(IReadOnlyDictionary<Guid, StockItem> stock, DateTime now)
    {
        EnsureActive();
        foreach (var line in Lines)
        {
            var item = stock[line.ProductId];
            item.OnHand -= line.Quantity;
            item.Reserved -= line.Quantity;
            item.UpdatedAtUtc = now;
        }

        Status = ReservationStatus.Committed;
        CompletedAtUtc = now;
    }

    /// <summary>Payment failed, order cancelled or reservation expired: units become available again.</summary>
    public void Release(IReadOnlyDictionary<Guid, StockItem> stock, DateTime now)
    {
        EnsureActive();
        foreach (var line in Lines)
        {
            var item = stock[line.ProductId];
            item.Reserved -= line.Quantity;
            item.UpdatedAtUtc = now;
        }

        Status = ReservationStatus.Released;
        CompletedAtUtc = now;
    }

    private void EnsureActive()
    {
        if (Status != ReservationStatus.Active)
        {
            throw new InvalidOperationException($"Reservation is {Status}.");
        }
    }
}

public sealed class ReservationLine
{
    public Guid Id { get; set; }
    public Guid ReservationId { get; set; }
    public Guid ProductId { get; set; }
    public int Quantity { get; set; }
}
