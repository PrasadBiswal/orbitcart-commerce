using System.ComponentModel.DataAnnotations;
using Orbitcart.BuildingBlocks.Validation;
using Orbitcart.Shipping.Api.Domain;

namespace Orbitcart.Shipping.Api.Contracts;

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

public sealed record CreateShipmentRequest
{
    [NotEmptyGuid]
    public Guid OrderId { get; init; }

    [Required]
    public AddressDto? Address { get; init; }

    [MaxLength(50)]
    public string? Carrier { get; init; }
}

public sealed record AddTrackingEventRequest
{
    public ShipmentStatus Status { get; init; }

    [MaxLength(100)]
    public string? Location { get; init; }

    [MaxLength(500)]
    public string? Note { get; init; }
}

public sealed record TrackingEventResponse(ShipmentStatus Status, string? Location, string? Note, DateTime OccurredAtUtc);

public sealed record ShipmentResponse(
    Guid Id, Guid OrderId, Guid CustomerId, string Carrier, string TrackingNumber, ShipmentStatus Status,
    AddressDto Address, DateTime CreatedAtUtc, DateTime? DeliveredAtUtc, IReadOnlyList<TrackingEventResponse> Events)
{
    public static ShipmentResponse From(Shipment s) =>
        new(s.Id, s.OrderId, s.CustomerId, s.Carrier, s.TrackingNumber, s.Status, AddressDto.From(s.Address),
            s.CreatedAtUtc, s.DeliveredAtUtc, Timeline(s));

    public static IReadOnlyList<TrackingEventResponse> Timeline(Shipment s) =>
        s.Events.OrderBy(e => e.OccurredAtUtc).Select(e => new TrackingEventResponse(e.Status, e.Location, e.Note, e.OccurredAtUtc)).ToList();
}

/// <summary>Public tracking view: no address, no customer id.</summary>
public sealed record PublicTrackingResponse(string TrackingNumber, string Carrier, ShipmentStatus Status, DateTime? DeliveredAtUtc, IReadOnlyList<TrackingEventResponse> Events);
