using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Auth;
using Orbitcart.BuildingBlocks.Validation;
using Orbitcart.Cart.Api.Clients;
using Orbitcart.Cart.Api.Contracts;
using Orbitcart.Cart.Api.Data;
using Orbitcart.Cart.Api.Domain;

namespace Orbitcart.Cart.Api.Endpoints;

/// <summary>All endpoints work on the caller's own cart (customer id = JWT "sub").</summary>
public static class CartEndpoints
{
    public static IEndpointRouteBuilder MapCartEndpoints(this IEndpointRouteBuilder app)
    {
        var cart = app.MapGroup("/api/cart").WithTags("Cart").RequireAuthorization();
        cart.MapGet("/", GetCart);
        cart.MapPost("/items", AddItem).WithValidation<AddItemRequest>();
        cart.MapPut("/items/{productId:guid}", UpdateItem).WithValidation<UpdateItemRequest>();
        cart.MapDelete("/items/{productId:guid}", RemoveItem);
        cart.MapDelete("/", ClearCart);
        return app;
    }

    private static Task<Domain.Cart?> LoadAsync(CartDbContext db, Guid customerId, CancellationToken ct) =>
        db.Carts.Include(c => c.Items).SingleOrDefaultAsync(c => c.CustomerId == customerId, ct);

    private static async Task<Ok<CartResponse>> GetCart(ClaimsPrincipal user, CartDbContext db, CancellationToken ct)
    {
        var customerId = user.GetUserId();
        var cart = await LoadAsync(db, customerId, ct);
        return TypedResults.Ok(cart is null ? CartResponse.Empty(customerId) : CartResponse.From(cart));
    }

    private static async Task<Results<Ok<CartResponse>, ProblemHttpResult>> AddItem(
        AddItemRequest request, ClaimsPrincipal user, CartDbContext db, ICatalogClient catalog, IPricingClient pricing,
        TimeProvider clock, CancellationToken ct)
    {
        // Product and price are checked live, so the cart never holds unsellable items
        var product = await catalog.GetProductAsync(request.ProductId, ct);
        if (product is null)
        {
            return TypedResults.Problem("Product not found or not available.", statusCode: StatusCodes.Status404NotFound);
        }

        var price = await pricing.GetPriceAsync(request.ProductId, ct);
        if (price is null)
        {
            return TypedResults.Problem("Product has no price yet.", statusCode: StatusCodes.Status409Conflict);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var customerId = user.GetUserId();
        var cart = await LoadAsync(db, customerId, ct);
        if (cart is null)
        {
            cart = new Domain.Cart { CustomerId = customerId, CreatedAtUtc = now };
            db.Carts.Add(cart);
        }

        if (cart.Items.Count > 0 && !string.Equals(cart.Currency, price.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return TypedResults.Problem("All items in a cart must use the same currency.", statusCode: StatusCodes.Status409Conflict);
        }

        var item = cart.Items.SingleOrDefault(i => i.ProductId == request.ProductId);
        if (item is null)
        {
            if (cart.Items.Count >= Domain.Cart.MaxItems)
            {
                return TypedResults.Problem($"A cart can hold at most {Domain.Cart.MaxItems} different products.",
                    statusCode: StatusCodes.Status409Conflict);
            }

            item = new CartItem { ProductId = request.ProductId };
            cart.Items.Add(item);
        }

        if (item.Quantity + request.Quantity > Domain.Cart.MaxQuantityPerItem)
        {
            return TypedResults.Problem($"At most {Domain.Cart.MaxQuantityPerItem} units per product.", statusCode: StatusCodes.Status409Conflict);
        }

        item.Quantity += request.Quantity;
        item.ProductName = product.Name;
        item.UnitPrice = price.FinalPrice;
        item.Currency = price.Currency.ToUpperInvariant();
        cart.UpdatedAtUtc = now;

        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(CartResponse.From(cart));
    }

    private static async Task<Results<Ok<CartResponse>, NotFound>> UpdateItem(
        Guid productId, UpdateItemRequest request, ClaimsPrincipal user, CartDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var cart = await LoadAsync(db, user.GetUserId(), ct);
        var item = cart?.Items.SingleOrDefault(i => i.ProductId == productId);
        if (cart is null || item is null)
        {
            return TypedResults.NotFound();
        }

        if (request.Quantity == 0)
        {
            cart.Items.Remove(item);
            db.CartItems.Remove(item);
        }
        else
        {
            item.Quantity = request.Quantity;
        }

        cart.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(CartResponse.From(cart));
    }

    private static async Task<Results<NoContent, NotFound>> RemoveItem(
        Guid productId, ClaimsPrincipal user, CartDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var cart = await LoadAsync(db, user.GetUserId(), ct);
        var item = cart?.Items.SingleOrDefault(i => i.ProductId == productId);
        if (cart is null || item is null)
        {
            return TypedResults.NotFound();
        }

        cart.Items.Remove(item);
        db.CartItems.Remove(item);
        cart.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    /// <summary>Called by the customer, or by order-api (with the customer's token) after a successful checkout.</summary>
    private static async Task<NoContent> ClearCart(ClaimsPrincipal user, CartDbContext db, CancellationToken ct)
    {
        var cart = await LoadAsync(db, user.GetUserId(), ct);
        if (cart is not null)
        {
            db.Carts.Remove(cart);
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.NoContent();
    }
}
