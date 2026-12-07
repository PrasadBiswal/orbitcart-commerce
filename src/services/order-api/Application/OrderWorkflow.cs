using Orbitcart.Order.Api.Clients;
using Orbitcart.Order.Api.Contracts;
using Orbitcart.Order.Api.Data;
using Orbitcart.Order.Api.Domain;

namespace Orbitcart.Order.Api.Application;

public sealed record WorkflowResult(Domain.Order? Order, int? ErrorStatus, string? Error)
{
    public static WorkflowResult Success(Domain.Order order) => new(order, null, null);
    public static WorkflowResult Fail(int status, string error) => new(null, status, error);
}

/// <summary>
/// Orchestrates checkout across services (an orchestrated saga, see docs/adr/0002):
/// <code>
/// cart → reserve stock → save order (Pending) → charge payment
///   ├─ declined → release stock → PaymentFailed
///   └─ paid     → Paid → commit stock, clear cart, create shipment, email, record sale (best effort)
/// </code>
/// Steps after payment are best-effort: a failure is logged and does not undo a paid order.
/// </summary>
public sealed class OrderWorkflow(
    OrderDbContext db,
    ICartClient cart,
    IInventoryClient inventory,
    IPaymentClient payments,
    IShippingClient shipping,
    INotificationClient notifications,
    IReportingClient reporting,
    OrderMetrics metrics,
    TimeProvider clock,
    ILogger<OrderWorkflow> logger)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<WorkflowResult> CheckoutAsync(Guid customerId, string? email, CheckoutRequest request, CancellationToken ct)
    {
        var snapshot = await cart.GetCartAsync(ct);
        if (snapshot.Items.Count == 0)
        {
            metrics.Rejected("empty_cart");
            return WorkflowResult.Fail(StatusCodes.Status400BadRequest, "Your cart is empty.");
        }

        // The id exists before the order is saved, so inventory can key the reservation by order (idempotent)
        var orderId = Guid.CreateVersion7(clock.GetUtcNow());
        var reservation = await inventory.ReserveAsync(orderId, snapshot.Items.Select(i => new StockLine(i.ProductId, i.Quantity)).ToList(), ct);
        if (!reservation.Succeeded)
        {
            metrics.Rejected("out_of_stock");
            return WorkflowResult.Fail(StatusCodes.Status409Conflict, reservation.Error ?? "Insufficient stock.");
        }

        var order = Domain.Order.Place(
            orderId, customerId, email,
            snapshot.Items.Select(i => new OrderLineInput(i.ProductId, i.ProductName, i.UnitPrice, i.Quantity)),
            snapshot.Currency, request.ShippingAddress!.ToDomain(), Now);
        order.ReservationId = reservation.ReservationId;
        db.Orders.Add(order);
        await db.SaveChangesAsync(ct); // if this fails, the reservation simply expires in inventory-api

        // From here money may move: finish the workflow even if the caller disconnects
        var none = CancellationToken.None;
        PaymentOutcome payment;
        try
        {
            payment = await payments.ChargeAsync(order.Id, order.Total, order.Currency, request.PaymentToken, none);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Payment call failed for order {OrderId}", order.Id);
            payment = new PaymentOutcome(false, null, "Payment service unavailable. Please try again.");
        }

        if (!payment.Succeeded)
        {
            await BestEffortAsync("release stock", order.Id, () => inventory.ReleaseAsync(order.ReservationId!.Value, none));
            order.PaymentId = payment.PaymentId;
            order.FailureReason = payment.FailureReason;
            order.TransitionTo(OrderStatus.PaymentFailed, payment.FailureReason, Now);
            await db.SaveChangesAsync(none);
            metrics.PaymentFailed();
            logger.LogInformation("Order {OrderNumber} payment failed: {Reason}", order.OrderNumber, payment.FailureReason);
            return WorkflowResult.Success(order);
        }

        order.PaymentId = payment.PaymentId;
        order.TransitionTo(OrderStatus.Paid, "Payment captured", Now);
        await db.SaveChangesAsync(none);

        await BestEffortAsync("commit stock", order.Id, () => inventory.CommitAsync(order.ReservationId!.Value, none));
        await BestEffortAsync("clear cart", order.Id, () => cart.ClearCartAsync(none));
        order.ShipmentId = await BestEffortAsync("create shipment", order.Id,
            async () => (Guid?)await shipping.CreateShipmentAsync(order.Id, order.ShippingAddress, none));
        if (order.CustomerEmail is { } recipient)
        {
            await BestEffortAsync("send confirmation", order.Id, () => notifications.SendEmailAsync(
                recipient,
                $"Order {order.OrderNumber} confirmed",
                $"Thanks for your order! Total paid: {order.Total:0.00} {order.Currency}.",
                order.Id, none));
        }

        await BestEffortAsync("record sale", order.Id, () => reporting.OrderPaidAsync(order, none));
        if (order.ShipmentId is not null)
        {
            await db.SaveChangesAsync(none);
        }

        metrics.OrderPlaced(order.Total, order.Currency);
        logger.LogInformation("Order {OrderNumber} paid ({Total} {Currency})", order.OrderNumber, order.Total, order.Currency);
        return WorkflowResult.Success(order);
    }

    /// <summary>Pending → release stock. Paid → refund first (must succeed), then cancel.</summary>
    public async Task<WorkflowResult> CancelAsync(Domain.Order order, string reason, CancellationToken ct)
    {
        if (!order.CanTransitionTo(OrderStatus.Cancelled))
        {
            return WorkflowResult.Fail(StatusCodes.Status409Conflict, $"An order that is {order.Status} cannot be cancelled.");
        }

        if (order.Status == OrderStatus.Paid && order.PaymentId is { } paymentId)
        {
            await payments.RefundAsync(paymentId, reason, ct); // no refund → no cancellation (503 if payment-api is down)
        }
        else if (order.Status == OrderStatus.Pending && order.ReservationId is { } reservationId)
        {
            await BestEffortAsync("release stock", order.Id, () => inventory.ReleaseAsync(reservationId, CancellationToken.None));
        }

        order.TransitionTo(OrderStatus.Cancelled, reason, Now);
        await db.SaveChangesAsync(CancellationToken.None);

        await BestEffortAsync("record cancellation", order.Id, () => reporting.OrderCancelledAsync(order.Id, CancellationToken.None));
        if (order.CustomerEmail is { } recipient)
        {
            await BestEffortAsync("send cancellation", order.Id, () => notifications.SendEmailAsync(
                recipient, $"Order {order.OrderNumber} cancelled", $"Your order was cancelled: {reason}", order.Id, CancellationToken.None));
        }

        metrics.Cancelled();
        return WorkflowResult.Success(order);
    }

    /// <summary>
    /// Admin moves a paid order along fulfilment: Shipped → Delivered.
    /// The shipment in shipping-api is updated first, so the two services never disagree:
    /// if shipping-api is down, the order is left unchanged (503) and the admin can retry.
    /// </summary>
    public async Task<WorkflowResult> AdvanceAsync(Domain.Order order, OrderStatus next, CancellationToken ct)
    {
        if (next is not (OrderStatus.Shipped or OrderStatus.Delivered))
        {
            return WorkflowResult.Fail(StatusCodes.Status400BadRequest, "Only Shipped or Delivered can be set here. Use /cancel to cancel.");
        }

        if (!order.CanTransitionTo(next))
        {
            return WorkflowResult.Fail(StatusCodes.Status409Conflict, $"An order that is {order.Status} cannot become {next}.");
        }

        if (order.ShipmentId is not { } shipmentId)
        {
            return WorkflowResult.Fail(StatusCodes.Status409Conflict, $"Order {order.OrderNumber} has no shipment, so it cannot be marked {next}.");
        }

        var shipmentStatus = next == OrderStatus.Shipped ? "InTransit" : "Delivered";
        await shipping.UpdateStatusAsync(shipmentId, shipmentStatus, $"Order marked {next} by admin", ct);

        order.TransitionTo(next, $"Marked {next} by admin", Now);
        await db.SaveChangesAsync(ct);

        if (next == OrderStatus.Shipped && order.CustomerEmail is { } recipient)
        {
            await BestEffortAsync("send shipped email", order.Id, () => notifications.SendEmailAsync(
                recipient, $"Order {order.OrderNumber} shipped", "Your order is on its way.", order.Id, CancellationToken.None));
        }

        return WorkflowResult.Success(order);
    }

    private async Task BestEffortAsync(string step, Guid orderId, Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Best-effort step '{Step}' failed for order {OrderId}", step, orderId);
        }
    }

    private async Task<T?> BestEffortAsync<T>(string step, Guid orderId, Func<Task<T?>> action)
    {
        try
        {
            return await action();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Best-effort step '{Step}' failed for order {OrderId}", step, orderId);
            return default;
        }
    }
}
