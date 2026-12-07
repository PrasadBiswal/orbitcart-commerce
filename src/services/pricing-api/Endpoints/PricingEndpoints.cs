using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Auth;
using Orbitcart.BuildingBlocks.Validation;
using Orbitcart.Pricing.Api.Contracts;
using Orbitcart.Pricing.Api.Data;
using Orbitcart.Pricing.Api.Domain;

namespace Orbitcart.Pricing.Api.Endpoints;

public static class PricingEndpoints
{
    public static IEndpointRouteBuilder MapPriceEndpoints(this IEndpointRouteBuilder app)
    {
        var prices = app.MapGroup("/api/prices").WithTags("Prices");
        prices.MapGet("/{productId:guid}", GetPrice);
        prices.MapPost("/query", QueryPrices).WithValidation<PriceQueryRequest>();
        prices.MapPut("/{productId:guid}", SetPrice).WithValidation<SetPriceRequest>().RequireAuthorization(Policies.Admin);
        return app;
    }

    public static IEndpointRouteBuilder MapDiscountEndpoints(this IEndpointRouteBuilder app)
    {
        var discounts = app.MapGroup("/api/discounts").WithTags("Discounts").RequireAuthorization(Policies.Admin);
        discounts.MapGet("/", ListDiscounts);
        discounts.MapPost("/", CreateDiscount).WithValidation<CreateDiscountRequest>();
        discounts.MapDelete("/{id:guid}", DeactivateDiscount);
        return app;
    }

    /// <summary>Loads active discounts for the given products (plus site-wide ones) in one query.</summary>
    private static Task<List<Discount>> ActiveDiscountsAsync(PricingDbContext db, ICollection<Guid> productIds, DateTime now, CancellationToken ct) =>
        db.Discounts.AsNoTracking()
            .Where(d => d.IsActive && d.StartsAtUtc <= now && d.EndsAtUtc > now
                        && (d.ProductId == null || productIds.Contains(d.ProductId.Value)))
            .ToListAsync(ct);

    private static async Task<Results<Ok<EffectivePrice>, NotFound>> GetPrice(Guid productId, PricingDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var price = await db.Prices.AsNoTracking().SingleOrDefaultAsync(p => p.ProductId == productId, ct);
        if (price is null)
        {
            return TypedResults.NotFound();
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var discounts = await ActiveDiscountsAsync(db, [productId], now, ct);
        return TypedResults.Ok(PriceCalculator.Calculate(price, discounts, now));
    }

    private static async Task<Ok<List<EffectivePrice>>> QueryPrices(PriceQueryRequest request, PricingDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var ids = request.ProductIds.Distinct().ToList();
        var now = clock.GetUtcNow().UtcDateTime;
        var prices = await db.Prices.AsNoTracking().Where(p => ids.Contains(p.ProductId)).ToListAsync(ct);
        var discounts = await ActiveDiscountsAsync(db, ids, now, ct);
        return TypedResults.Ok(prices.Select(p => PriceCalculator.Calculate(p, discounts, now)).ToList());
    }

    private static async Task<Ok<EffectivePrice>> SetPrice(
        Guid productId, SetPriceRequest request, PricingDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var price = await db.Prices.SingleOrDefaultAsync(p => p.ProductId == productId, ct);
        if (price is null)
        {
            price = new Price { ProductId = productId };
            db.Prices.Add(price);
        }

        price.Amount = request.Amount;
        price.Currency = request.Currency.ToUpperInvariant();
        price.UpdatedAtUtc = now;
        await db.SaveChangesAsync(ct);

        var discounts = await ActiveDiscountsAsync(db, [productId], now, ct);
        return TypedResults.Ok(PriceCalculator.Calculate(price, discounts, now));
    }

    private static async Task<Ok<List<DiscountResponse>>> ListDiscounts(PricingDbContext db, bool? activeOnly, CancellationToken ct)
    {
        var query = db.Discounts.AsNoTracking();
        if (activeOnly == true)
        {
            query = query.Where(d => d.IsActive);
        }

        var discounts = await query.OrderByDescending(d => d.StartsAtUtc).ToListAsync(ct);
        return TypedResults.Ok(discounts.Select(DiscountResponse.From).ToList());
    }

    private static async Task<Created<DiscountResponse>> CreateDiscount(
        CreateDiscountRequest request, PricingDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var discount = new Discount
        {
            Name = request.Name.Trim(),
            ProductId = request.ProductId,
            Percentage = request.Percentage,
            StartsAtUtc = request.StartsAtUtc,
            EndsAtUtc = request.EndsAtUtc,
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime,
        };
        db.Discounts.Add(discount);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/discounts/{discount.Id}", DiscountResponse.From(discount));
    }

    private static async Task<Results<NoContent, NotFound>> DeactivateDiscount(Guid id, PricingDbContext db, CancellationToken ct)
    {
        var discount = await db.Discounts.SingleOrDefaultAsync(d => d.Id == id, ct);
        if (discount is null)
        {
            return TypedResults.NotFound();
        }

        discount.IsActive = false;
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }
}
