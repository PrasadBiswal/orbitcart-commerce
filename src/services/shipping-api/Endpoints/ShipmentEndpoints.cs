using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Auth;
using Orbitcart.BuildingBlocks.Validation;
using Orbitcart.Shipping.Api.Contracts;
using Orbitcart.Shipping.Api.Data;
using Orbitcart.Shipping.Api.Domain;

namespace Orbitcart.Shipping.Api.Endpoints;

public static class ShipmentEndpoints
{
    public static IEndpointRouteBuilder MapShipmentEndpoints(this IEndpointRouteBuilder app)
    {
        var shipments = app.MapGroup("/api/shipments").WithTags("Shipments");
        shipments.MapPost("/", Create).WithValidation<CreateShipmentRequest>().RequireAuthorization();
        shipments.MapGet("/{id:guid}", GetById).RequireAuthorization();
        shipments.MapGet("/by-order/{orderId:guid}", GetByOrder).RequireAuthorization();
        shipments.MapPost("/{id:guid}/events", AddEvent).WithValidation<AddTrackingEventRequest>().RequireAuthorization(Policies.Admin);
        shipments.MapGet("/track/{trackingNumber}", Track); // public, like a courier tracking page
        return app;
    }

    /// <summary>Called by order-api after payment. Idempotent per order.</summary>
    private static async Task<Results<Created<ShipmentResponse>, Ok<ShipmentResponse>>> Create(
        CreateShipmentRequest request, ClaimsPrincipal user, ShippingDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var existing = await db.Shipments.Include(s => s.Events).SingleOrDefaultAsync(s => s.OrderId == request.OrderId, ct);
        if (existing is not null)
        {
            return TypedResults.Ok(ShipmentResponse.From(existing));
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var shipment = new Shipment
        {
            OrderId = request.OrderId,
            CustomerId = user.GetUserId(),
            Carrier = string.IsNullOrWhiteSpace(request.Carrier) ? Shipment.DefaultCarrier : request.Carrier.Trim(),
            TrackingNumber = Shipment.NewTrackingNumber(now),
            Status = ShipmentStatus.Created,
            Address = request.Address!.ToDomain(),
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        shipment.Events.Add(new TrackingEvent { Status = ShipmentStatus.Created, Note = "Shipment created", OccurredAtUtc = now });

        db.Shipments.Add(shipment);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/shipments/{shipment.Id}", ShipmentResponse.From(shipment));
    }

    private static async Task<Results<Ok<ShipmentResponse>, NotFound>> GetById(Guid id, ClaimsPrincipal user, ShippingDbContext db, CancellationToken ct)
    {
        var shipment = await db.Shipments.AsNoTracking().Include(s => s.Events).SingleOrDefaultAsync(s => s.Id == id, ct);
        return shipment is null || !user.CanAccess(shipment.CustomerId) ? TypedResults.NotFound() : TypedResults.Ok(ShipmentResponse.From(shipment));
    }

    private static async Task<Results<Ok<ShipmentResponse>, NotFound>> GetByOrder(Guid orderId, ClaimsPrincipal user, ShippingDbContext db, CancellationToken ct)
    {
        var shipment = await db.Shipments.AsNoTracking().Include(s => s.Events).SingleOrDefaultAsync(s => s.OrderId == orderId, ct);
        return shipment is null || !user.CanAccess(shipment.CustomerId) ? TypedResults.NotFound() : TypedResults.Ok(ShipmentResponse.From(shipment));
    }

    private static async Task<Results<Ok<ShipmentResponse>, NotFound, ProblemHttpResult>> AddEvent(
        Guid id, AddTrackingEventRequest request, ShippingDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var shipment = await db.Shipments.Include(s => s.Events).SingleOrDefaultAsync(s => s.Id == id, ct);
        if (shipment is null)
        {
            return TypedResults.NotFound();
        }

        if (!shipment.CanMoveTo(request.Status))
        {
            return TypedResults.Problem($"Cannot move a shipment from {shipment.Status} to {request.Status}.",
                statusCode: StatusCodes.Status409Conflict);
        }

        var trackingEvent = shipment.MoveTo(request.Status, request.Location?.Trim(), request.Note?.Trim(), clock.GetUtcNow().UtcDateTime);
        db.TrackingEvents.Add(trackingEvent);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ShipmentResponse.From(shipment));
    }

    private static async Task<Results<Ok<PublicTrackingResponse>, NotFound>> Track(string trackingNumber, ShippingDbContext db, CancellationToken ct)
    {
        var shipment = await db.Shipments.AsNoTracking().Include(s => s.Events)
            .SingleOrDefaultAsync(s => s.TrackingNumber == trackingNumber.ToUpperInvariant(), ct);
        return shipment is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(new PublicTrackingResponse(shipment.TrackingNumber, shipment.Carrier, shipment.Status,
                shipment.DeliveredAtUtc, ShipmentResponse.Timeline(shipment)));
    }
}
