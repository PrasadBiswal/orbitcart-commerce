using System.Net;
using Microsoft.AspNetCore.Mvc;
using Orbitcart.Order.Api.Domain;

namespace Orbitcart.Order.Api.Clients;

// ---------- Contracts order-api relies on (only the fields it needs) ----------

public sealed record CartLine(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity);

public sealed record CartSnapshot(IReadOnlyList<CartLine> Items, decimal Subtotal, string Currency);

public sealed record StockLine(Guid ProductId, int Quantity);

public sealed record ReservationOutcome(bool Succeeded, Guid? ReservationId, string? Error);

public sealed record PaymentOutcome(bool Succeeded, Guid? PaymentId, string? FailureReason);

public interface ICartClient
{
    Task<CartSnapshot> GetCartAsync(CancellationToken ct);
    Task ClearCartAsync(CancellationToken ct);
}

public interface IInventoryClient
{
    Task<ReservationOutcome> ReserveAsync(Guid orderId, IReadOnlyList<StockLine> lines, CancellationToken ct);
    Task CommitAsync(Guid reservationId, CancellationToken ct);
    Task ReleaseAsync(Guid reservationId, CancellationToken ct);
}

public interface IPaymentClient
{
    Task<PaymentOutcome> ChargeAsync(Guid orderId, decimal amount, string currency, string paymentToken, CancellationToken ct);
    Task RefundAsync(Guid paymentId, string reason, CancellationToken ct);
}

public interface IShippingClient
{
    Task<Guid> CreateShipmentAsync(Guid orderId, ShippingAddress address, CancellationToken ct);

    /// <summary>Moves the shipment forward (InTransit, Delivered). A shipment already at or past that status counts as done.</summary>
    Task UpdateStatusAsync(Guid shipmentId, string status, string note, CancellationToken ct);
}

public interface INotificationClient
{
    Task SendEmailAsync(string recipient, string subject, string body, Guid correlationId, CancellationToken ct);
}

public interface IReportingClient
{
    Task OrderPaidAsync(Domain.Order order, CancellationToken ct);
    Task OrderCancelledAsync(Guid orderId, CancellationToken ct);
}

// ---------- HTTP implementations (the user's bearer token is forwarded automatically) ----------

internal static class ResponseExtensions
{
    public static async Task<string> ReadProblemAsync(this HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(ct);
            return problem?.Detail ?? problem?.Title ?? response.ReasonPhrase ?? "Request failed.";
        }
        catch (System.Text.Json.JsonException)
        {
            return response.ReasonPhrase ?? "Request failed.";
        }
    }
}

public sealed class CartClient(HttpClient http) : ICartClient
{
    public async Task<CartSnapshot> GetCartAsync(CancellationToken ct) =>
        await http.GetFromJsonAsync<CartSnapshot>("/api/cart", ct) ?? new CartSnapshot([], 0m, "AUD");

    public async Task ClearCartAsync(CancellationToken ct) =>
        (await http.DeleteAsync("/api/cart", ct)).EnsureSuccessStatusCode();
}

public sealed class InventoryClient(HttpClient http) : IInventoryClient
{
    private sealed record ReservationDto(Guid Id);

    public async Task<ReservationOutcome> ReserveAsync(Guid orderId, IReadOnlyList<StockLine> lines, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync("/api/reservations", new { orderId, lines }, ct);
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            return new ReservationOutcome(false, null, await response.ReadProblemAsync(ct));
        }

        response.EnsureSuccessStatusCode();
        var reservation = await response.Content.ReadFromJsonAsync<ReservationDto>(ct);
        return new ReservationOutcome(true, reservation!.Id, null);
    }

    public async Task CommitAsync(Guid reservationId, CancellationToken ct) =>
        (await http.PostAsync($"/api/reservations/{reservationId}/commit", null, ct)).EnsureSuccessStatusCode();

    public async Task ReleaseAsync(Guid reservationId, CancellationToken ct) =>
        (await http.PostAsync($"/api/reservations/{reservationId}/release", null, ct)).EnsureSuccessStatusCode();
}

public sealed class PaymentClient(HttpClient http) : IPaymentClient
{
    private sealed record PaymentDto(Guid Id, string Status, string? FailureReason);

    public async Task<PaymentOutcome> ChargeAsync(Guid orderId, decimal amount, string currency, string paymentToken, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync("/api/payments", new { orderId, amount, currency, paymentToken }, ct);
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            return new PaymentOutcome(false, null, await response.ReadProblemAsync(ct));
        }

        response.EnsureSuccessStatusCode();
        var payment = await response.Content.ReadFromJsonAsync<PaymentDto>(ct);
        return payment!.Status == "Succeeded"
            ? new PaymentOutcome(true, payment.Id, null)
            : new PaymentOutcome(false, payment.Id, payment.FailureReason ?? "Payment declined.");
    }

    public async Task RefundAsync(Guid paymentId, string reason, CancellationToken ct) =>
        (await http.PostAsJsonAsync($"/api/payments/{paymentId}/refunds", new { reason }, ct)).EnsureSuccessStatusCode();
}

public sealed class ShippingClient(HttpClient http) : IShippingClient
{
    private sealed record ShipmentDto(Guid Id);

    public async Task<Guid> CreateShipmentAsync(Guid orderId, ShippingAddress address, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync("/api/shipments", new { orderId, address }, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ShipmentDto>(ct))!.Id;
    }

    public async Task UpdateStatusAsync(Guid shipmentId, string status, string note, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync($"/api/shipments/{shipmentId}/events", new { status, note }, ct);
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            return; // shipments only move forward: 409 means it is already at (or past) this status, e.g. on a retry
        }

        response.EnsureSuccessStatusCode();
    }
}

public sealed class NotificationClient(HttpClient http) : INotificationClient
{
    public async Task SendEmailAsync(string recipient, string subject, string body, Guid correlationId, CancellationToken ct) =>
        (await http.PostAsJsonAsync("/api/notifications", new { channel = "Email", recipient, subject, body, correlationId }, ct))
            .EnsureSuccessStatusCode();
}

public sealed class ReportingClient(HttpClient http) : IReportingClient
{
    public async Task OrderPaidAsync(Domain.Order order, CancellationToken ct)
    {
        var body = new
        {
            orderId = order.Id,
            orderNumber = order.OrderNumber,
            customerId = order.CustomerId,
            orderedAtUtc = order.CreatedAtUtc,
            total = order.Total,
            currency = order.Currency,
            lines = order.Lines.Select(l => new { productId = l.ProductId, productName = l.ProductName, quantity = l.Quantity, lineTotal = l.LineTotal }),
        };
        (await http.PostAsJsonAsync("/api/events/order-paid", body, ct)).EnsureSuccessStatusCode();
    }

    public async Task OrderCancelledAsync(Guid orderId, CancellationToken ct) =>
        (await http.PostAsJsonAsync("/api/events/order-cancelled", new { orderId }, ct)).EnsureSuccessStatusCode();
}
