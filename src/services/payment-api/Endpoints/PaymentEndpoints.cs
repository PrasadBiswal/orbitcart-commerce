using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Auth;
using Orbitcart.BuildingBlocks.Validation;
using Orbitcart.Payment.Api.Contracts;
using Orbitcart.Payment.Api.Data;
using Orbitcart.Payment.Api.Domain;
using Orbitcart.Payment.Api.Gateway;

namespace Orbitcart.Payment.Api.Endpoints;

public static class PaymentEndpoints
{
    public static IEndpointRouteBuilder MapPaymentEndpoints(this IEndpointRouteBuilder app)
    {
        var payments = app.MapGroup("/api/payments").WithTags("Payments").RequireAuthorization();
        payments.MapPost("/", Charge).WithValidation<ChargeRequest>();
        payments.MapGet("/{id:guid}", GetById);
        payments.MapGet("/by-order/{orderId:guid}", GetByOrder);
        payments.MapPost("/{id:guid}/refunds", AddRefund).WithValidation<RefundRequest>();
        return app;
    }

    /// <summary>
    /// Charges once per order. A retry for the same order returns the first result (200) instead of charging again,
    /// so order-api can safely retry after a timeout.
    /// </summary>
    private static async Task<Results<Created<PaymentResponse>, Ok<PaymentResponse>, ProblemHttpResult>> Charge(
        ChargeRequest request, ClaimsPrincipal user, PaymentDbContext db, IPaymentGateway gateway, TimeProvider clock,
        ILogger<Program> logger, CancellationToken ct)
    {
        var existing = await db.Payments.Include(p => p.Refunds).SingleOrDefaultAsync(p => p.OrderId == request.OrderId, ct);
        if (existing is not null)
        {
            return existing.Amount == request.Amount
                ? TypedResults.Ok(PaymentResponse.From(existing))
                : TypedResults.Problem("A payment with a different amount already exists for this order.", statusCode: StatusCodes.Status409Conflict);
        }

        var result = await gateway.ChargeAsync(request.Amount, request.Currency, request.PaymentToken, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var payment = new Domain.Payment
        {
            OrderId = request.OrderId,
            CustomerId = user.GetUserId(),
            Amount = request.Amount,
            Currency = request.Currency.ToUpperInvariant(),
            Status = result.Approved ? PaymentStatus.Succeeded : PaymentStatus.Declined,
            ProviderReference = result.Reference,
            FailureReason = result.DeclineReason,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };
        db.Payments.Add(payment);
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Payment {PaymentId} for order {OrderId}: {Status}", payment.Id, payment.OrderId, payment.Status);
        return TypedResults.Created($"/api/payments/{payment.Id}", PaymentResponse.From(payment));
    }

    private static async Task<Results<Ok<PaymentResponse>, NotFound>> GetById(Guid id, ClaimsPrincipal user, PaymentDbContext db, CancellationToken ct)
    {
        var payment = await db.Payments.AsNoTracking().Include(p => p.Refunds).SingleOrDefaultAsync(p => p.Id == id, ct);
        return payment is null || !user.CanAccess(payment.CustomerId) ? TypedResults.NotFound() : TypedResults.Ok(PaymentResponse.From(payment));
    }

    private static async Task<Results<Ok<PaymentResponse>, NotFound>> GetByOrder(Guid orderId, ClaimsPrincipal user, PaymentDbContext db, CancellationToken ct)
    {
        var payment = await db.Payments.AsNoTracking().Include(p => p.Refunds).SingleOrDefaultAsync(p => p.OrderId == orderId, ct);
        return payment is null || !user.CanAccess(payment.CustomerId) ? TypedResults.NotFound() : TypedResults.Ok(PaymentResponse.From(payment));
    }

    private static async Task<Results<Ok<PaymentResponse>, NotFound, ProblemHttpResult>> AddRefund(
        Guid id, RefundRequest request, ClaimsPrincipal user, PaymentDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var payment = await db.Payments.Include(p => p.Refunds).SingleOrDefaultAsync(p => p.Id == id, ct);
        if (payment is null || !user.CanAccess(payment.CustomerId))
        {
            return TypedResults.NotFound();
        }

        var amount = request.Amount ?? payment.RefundableAmount;
        if (amount <= 0 || amount > payment.RefundableAmount)
        {
            return TypedResults.Problem($"Refundable amount is {payment.RefundableAmount:0.00} {payment.Currency}.",
                statusCode: StatusCodes.Status409Conflict);
        }

        payment.AddRefund(amount, request.Reason.Trim(), clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        return TypedResults.Ok(PaymentResponse.From(payment));
    }
}
