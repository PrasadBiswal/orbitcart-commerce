using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Auth;
using Orbitcart.BuildingBlocks.Validation;
using Orbitcart.Inventory.Api.Contracts;
using Orbitcart.Inventory.Api.Data;
using Orbitcart.Inventory.Api.Domain;

namespace Orbitcart.Inventory.Api.Endpoints;

public static class InventoryEndpoints
{
    public static IEndpointRouteBuilder MapStockEndpoints(this IEndpointRouteBuilder app)
    {
        var stock = app.MapGroup("/api/stock").WithTags("Stock");
        stock.MapGet("/{productId:guid}", GetStock);
        stock.MapPut("/{productId:guid}", SetStock).WithValidation<SetStockRequest>().RequireAuthorization(Policies.Admin);
        return app;
    }

    public static IEndpointRouteBuilder MapReservationEndpoints(this IEndpointRouteBuilder app)
    {
        var reservations = app.MapGroup("/api/reservations").WithTags("Reservations").RequireAuthorization();
        reservations.MapPost("/", Reserve).WithValidation<ReserveRequest>();
        reservations.MapGet("/{id:guid}", GetReservation);
        reservations.MapPost("/{id:guid}/commit", Commit);
        reservations.MapPost("/{id:guid}/release", Release);
        return app;
    }

    private static async Task<Results<Ok<StockResponse>, NotFound>> GetStock(Guid productId, InventoryDbContext db, CancellationToken ct)
    {
        var item = await db.StockItems.AsNoTracking().SingleOrDefaultAsync(s => s.ProductId == productId, ct);
        return item is null ? TypedResults.NotFound() : TypedResults.Ok(StockResponse.From(item));
    }

    private static async Task<Results<Ok<StockResponse>, ProblemHttpResult>> SetStock(
        Guid productId, SetStockRequest request, InventoryDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var item = await db.StockItems.SingleOrDefaultAsync(s => s.ProductId == productId, ct);
        if (item is null)
        {
            item = new StockItem { ProductId = productId };
            db.StockItems.Add(item);
        }
        else if (request.OnHand < item.Reserved)
        {
            return TypedResults.Problem($"On-hand cannot be lower than the {item.Reserved} units currently reserved.",
                statusCode: StatusCodes.Status409Conflict);
        }

        item.OnHand = request.OnHand;
        item.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(StockResponse.From(item));
    }

    /// <summary>
    /// Reserves every line or nothing. Idempotent per order: repeating the call returns the existing reservation.
    /// </summary>
    private static async Task<Results<Created<ReservationResponse>, Ok<ReservationResponse>, ProblemHttpResult>> Reserve(
        ReserveRequest request, InventoryDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var existing = await db.Reservations.Include(r => r.Lines).SingleOrDefaultAsync(r => r.OrderId == request.OrderId, ct);
        if (existing is not null)
        {
            return TypedResults.Ok(ReservationResponse.From(existing));
        }

        var wanted = request.Lines
            .GroupBy(l => l.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        var productIds = wanted.Keys.ToList();
        var stock = await db.StockItems.Where(s => productIds.Contains(s.ProductId)).ToDictionaryAsync(s => s.ProductId, ct);

        var shortages = wanted
            .Select(w => new Shortage(w.Key, w.Value, stock.TryGetValue(w.Key, out var s) ? s.Available : 0))
            .Where(s => s.Available < s.Requested)
            .ToList();
        if (shortages.Count > 0)
        {
            return TypedResults.Problem(
                title: "Insufficient stock",
                detail: "One or more products do not have enough stock.",
                statusCode: StatusCodes.Status409Conflict,
                extensions: new Dictionary<string, object?> { ["shortages"] = shortages });
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var reservation = new Reservation
        {
            OrderId = request.OrderId,
            Status = ReservationStatus.Active,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.Add(Reservation.Lifetime),
        };
        foreach (var (productId, quantity) in wanted)
        {
            reservation.Lines.Add(new ReservationLine { ProductId = productId, Quantity = quantity });
            stock[productId].Reserved += quantity;
            stock[productId].UpdatedAtUtc = now;
        }

        db.Reservations.Add(reservation);
        await db.SaveChangesAsync(ct); // a concurrent change to the same stock rows → 409 via DbUpdateConcurrencyException
        return TypedResults.Created($"/api/reservations/{reservation.Id}", ReservationResponse.From(reservation));
    }

    private static async Task<Results<Ok<ReservationResponse>, NotFound>> GetReservation(Guid id, InventoryDbContext db, CancellationToken ct)
    {
        var reservation = await db.Reservations.AsNoTracking().Include(r => r.Lines).SingleOrDefaultAsync(r => r.Id == id, ct);
        return reservation is null ? TypedResults.NotFound() : TypedResults.Ok(ReservationResponse.From(reservation));
    }

    private static Task<Results<Ok<ReservationResponse>, NotFound, ProblemHttpResult>> Commit(
        Guid id, InventoryDbContext db, TimeProvider clock, CancellationToken ct) =>
        CompleteAsync(id, ReservationStatus.Committed, db, clock, ct);

    private static Task<Results<Ok<ReservationResponse>, NotFound, ProblemHttpResult>> Release(
        Guid id, InventoryDbContext db, TimeProvider clock, CancellationToken ct) =>
        CompleteAsync(id, ReservationStatus.Released, db, clock, ct);

    /// <summary>Commit or release; repeating the same action is a no-op, the opposite action is a conflict.</summary>
    private static async Task<Results<Ok<ReservationResponse>, NotFound, ProblemHttpResult>> CompleteAsync(
        Guid id, ReservationStatus target, InventoryDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var reservation = await db.Reservations.Include(r => r.Lines).SingleOrDefaultAsync(r => r.Id == id, ct);
        if (reservation is null)
        {
            return TypedResults.NotFound();
        }

        if (reservation.Status == target)
        {
            return TypedResults.Ok(ReservationResponse.From(reservation));
        }

        if (reservation.Status != ReservationStatus.Active)
        {
            return TypedResults.Problem($"Reservation is already {reservation.Status}.", statusCode: StatusCodes.Status409Conflict);
        }

        var productIds = reservation.Lines.Select(l => l.ProductId).ToList();
        var stock = await db.StockItems.Where(s => productIds.Contains(s.ProductId)).ToDictionaryAsync(s => s.ProductId, ct);
        var now = clock.GetUtcNow().UtcDateTime;

        if (target == ReservationStatus.Committed)
        {
            reservation.Commit(stock, now);
        }
        else
        {
            reservation.Release(stock, now);
        }

        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(ReservationResponse.From(reservation));
    }
}
