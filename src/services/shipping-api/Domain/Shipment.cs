using System.Security.Cryptography;

namespace Orbitcart.Shipping.Api.Domain;

/// <summary>Ordered lifecycle: a shipment only ever moves forward.</summary>
public enum ShipmentStatus
{
    Created = 0,
    InTransit = 1,
    OutForDelivery = 2,
    Delivered = 3,
}

public sealed class Shipment
{
    public const string DefaultCarrier = "AusPost";

    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public Guid CustomerId { get; set; }
    public string Carrier { get; set; } = DefaultCarrier;
    public string TrackingNumber { get; set; } = string.Empty;
    public ShipmentStatus Status { get; set; }
    public ShippingAddress Address { get; set; } = new();
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public DateTime? DeliveredAtUtc { get; set; }
    public List<TrackingEvent> Events { get; } = [];

    /// <summary>e.g. ORB261205483920 — prefix, yyMMdd, 6 random digits.</summary>
    public static string NewTrackingNumber(DateTime now) =>
        $"ORB{now:yyMMdd}{RandomNumberGenerator.GetInt32(0, 1_000_000):D6}";

    public bool CanMoveTo(ShipmentStatus next) => next > Status;

    public TrackingEvent MoveTo(ShipmentStatus next, string? location, string? note, DateTime now)
    {
        if (!CanMoveTo(next))
        {
            throw new InvalidOperationException($"Cannot move a shipment from {Status} to {next}.");
        }

        Status = next;
        UpdatedAtUtc = now;
        if (next == ShipmentStatus.Delivered)
        {
            DeliveredAtUtc = now;
        }

        var trackingEvent = new TrackingEvent { ShipmentId = Id, Status = next, Location = location, Note = note, OccurredAtUtc = now };
        Events.Add(trackingEvent);
        return trackingEvent;
    }
}

/// <summary>Snapshot of the delivery address at the time of shipping (owned type, stored in the Shipments table).</summary>
public sealed class ShippingAddress
{
    public string RecipientName { get; set; } = string.Empty;
    public string Line1 { get; set; } = string.Empty;
    public string? Line2 { get; set; }
    public string City { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string PostalCode { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
}

public sealed class TrackingEvent
{
    public Guid Id { get; set; }
    public Guid ShipmentId { get; set; }
    public ShipmentStatus Status { get; set; }
    public string? Location { get; set; }
    public string? Note { get; set; }
    public DateTime OccurredAtUtc { get; set; }
}
