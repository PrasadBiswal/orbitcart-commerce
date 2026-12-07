using System.ComponentModel.DataAnnotations;
using Orbitcart.BuildingBlocks.Validation;
using Orbitcart.Inventory.Api.Domain;

namespace Orbitcart.Inventory.Api.Contracts;

public sealed record SetStockRequest
{
    [Range(0, 1_000_000)]
    public int OnHand { get; init; }
}

public sealed record StockResponse(Guid ProductId, int OnHand, int Reserved, int Available, DateTime UpdatedAtUtc)
{
    public static StockResponse From(StockItem s) => new(s.ProductId, s.OnHand, s.Reserved, s.Available, s.UpdatedAtUtc);
}

public sealed record ReserveRequest
{
    [NotEmptyGuid]
    public Guid OrderId { get; init; }

    [Required, MinLength(1), MaxLength(100)]
    public List<ReserveLine> Lines { get; init; } = [];
}

public sealed record ReserveLine
{
    [NotEmptyGuid]
    public Guid ProductId { get; init; }

    [Range(1, 1000)]
    public int Quantity { get; init; }
}

public sealed record Shortage(Guid ProductId, int Requested, int Available);

public sealed record ReservationLineResponse(Guid ProductId, int Quantity);

public sealed record ReservationResponse(
    Guid Id, Guid OrderId, ReservationStatus Status, DateTime CreatedAtUtc, DateTime ExpiresAtUtc,
    IReadOnlyList<ReservationLineResponse> Lines)
{
    public static ReservationResponse From(Reservation r) =>
        new(r.Id, r.OrderId, r.Status, r.CreatedAtUtc, r.ExpiresAtUtc,
            r.Lines.Select(l => new ReservationLineResponse(l.ProductId, l.Quantity)).ToList());
}
