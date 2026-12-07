using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Auth;
using Orbitcart.BuildingBlocks.Paging;
using Orbitcart.BuildingBlocks.Validation;
using Orbitcart.Order.Api.Application;
using Orbitcart.Order.Api.Contracts;
using Orbitcart.Order.Api.Data;

namespace Orbitcart.Order.Api.Endpoints;

public static class OrderEndpoints
{
    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var orders = app.MapGroup("/api/orders").WithTags("Orders").RequireAuthorization();
        orders.MapPost("/", Checkout).WithValidation<CheckoutRequest>();
        orders.MapGet("/", ListMine);
        orders.MapGet("/{id:guid}", GetById);
        orders.MapPost("/{id:guid}/cancel", Cancel).WithValidation<CancelOrderRequest>();
        orders.MapPatch("/{id:guid}/status", UpdateStatus).WithValidation<UpdateOrderStatusRequest>().RequireAuthorization(Policies.Admin);
        return app;
    }

    private static Task<Domain.Order?> LoadAsync(OrderDbContext db, Guid id, CancellationToken ct) =>
        db.Orders.Include(o => o.Lines).Include(o => o.History).SingleOrDefaultAsync(o => o.Id == id, ct);

    /// <summary>
    /// 201 with the order (status Paid or PaymentFailed), 400 if the cart is empty, 409 if stock is short.
    /// </summary>
    private static async Task<Results<Created<OrderResponse>, ProblemHttpResult>> Checkout(
        CheckoutRequest request, ClaimsPrincipal user, OrderWorkflow workflow, CancellationToken ct)
    {
        var result = await workflow.CheckoutAsync(user.GetUserId(), user.GetEmail(), request, ct);
        return result.Order is { } order
            ? TypedResults.Created($"/api/orders/{order.Id}", OrderResponse.From(order))
            : TypedResults.Problem(result.Error, statusCode: result.ErrorStatus);
    }

    private static async Task<Ok<PagedResult<OrderSummaryResponse>>> ListMine(
        ClaimsPrincipal user, OrderDbContext db, int? page, int? pageSize, CancellationToken ct)
    {
        var customerId = user.GetUserId();
        var result = await db.Orders.AsNoTracking()
            .Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.CreatedAtUtc)
            .Select(o => new OrderSummaryResponse(o.Id, o.OrderNumber, o.Status, o.Total, o.Currency, o.Lines.Sum(l => l.Quantity), o.CreatedAtUtc))
            .ToPagedResultAsync(PageRequest.From(page, pageSize), ct);
        return TypedResults.Ok(result);
    }

    private static async Task<Results<Ok<OrderResponse>, NotFound>> GetById(Guid id, ClaimsPrincipal user, OrderDbContext db, CancellationToken ct)
    {
        var order = await LoadAsync(db, id, ct);
        return order is null || !user.CanAccess(order.CustomerId) ? TypedResults.NotFound() : TypedResults.Ok(OrderResponse.From(order));
    }

    private static async Task<Results<Ok<OrderResponse>, NotFound, ProblemHttpResult>> Cancel(
        Guid id, CancelOrderRequest request, ClaimsPrincipal user, OrderDbContext db, OrderWorkflow workflow, CancellationToken ct)
    {
        var order = await LoadAsync(db, id, ct);
        if (order is null || !user.CanAccess(order.CustomerId))
        {
            return TypedResults.NotFound();
        }

        var reason = string.IsNullOrWhiteSpace(request.Reason) ? "Cancelled by customer" : request.Reason.Trim();
        var result = await workflow.CancelAsync(order, reason, ct);
        return result.Order is not null
            ? TypedResults.Ok(OrderResponse.From(result.Order))
            : TypedResults.Problem(result.Error, statusCode: result.ErrorStatus);
    }

    private static async Task<Results<Ok<OrderResponse>, NotFound, ProblemHttpResult>> UpdateStatus(
        Guid id, UpdateOrderStatusRequest request, OrderDbContext db, OrderWorkflow workflow, CancellationToken ct)
    {
        var order = await LoadAsync(db, id, ct);
        if (order is null)
        {
            return TypedResults.NotFound();
        }

        var result = await workflow.AdvanceAsync(order, request.Status, ct);
        return result.Order is not null
            ? TypedResults.Ok(OrderResponse.From(result.Order))
            : TypedResults.Problem(result.Error, statusCode: result.ErrorStatus);
    }
}
