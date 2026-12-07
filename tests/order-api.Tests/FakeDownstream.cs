using Microsoft.Extensions.DependencyInjection;
using Orbitcart.Order.Api.Clients;
using Orbitcart.Order.Api.Domain;

namespace Orbitcart.Order.Api.Tests;

/// <summary>Stands in for cart, inventory, payment, shipping, notification and reporting services.</summary>
public sealed class FakeDownstream : ICartClient, IInventoryClient, IPaymentClient, IShippingClient, INotificationClient, IReportingClient
{
    public List<CartLine> CartItems { get; } = [];
    public bool StockAvailable { get; set; } = true;
    public bool PaymentServiceDown { get; set; }
    public bool ShippingServiceDown { get; set; }

    public bool CartCleared { get; private set; }
    public List<Guid> Committed { get; } = [];
    public List<Guid> Released { get; } = [];
    public List<Guid> Refunded { get; } = [];
    public List<Guid> Shipments { get; } = [];
    public List<(Guid ShipmentId, string Status)> ShipmentUpdates { get; } = [];
    public List<string> Emails { get; } = [];
    public List<Guid> SalesRecorded { get; } = [];
    public List<Guid> SalesCancelled { get; } = [];

    public void Reset()
    {
        CartItems.Clear();
        StockAvailable = true;
        PaymentServiceDown = false;
        ShippingServiceDown = false;
        CartCleared = false;
        Committed.Clear();
        Released.Clear();
        Refunded.Clear();
        Shipments.Clear();
        ShipmentUpdates.Clear();
        Emails.Clear();
        SalesRecorded.Clear();
        SalesCancelled.Clear();
    }

    public Task<CartSnapshot> GetCartAsync(CancellationToken ct) =>
        Task.FromResult(new CartSnapshot(CartItems.ToList(), CartItems.Sum(i => i.UnitPrice * i.Quantity), "AUD"));

    public Task ClearCartAsync(CancellationToken ct)
    {
        CartCleared = true;
        return Task.CompletedTask;
    }

    public Task<ReservationOutcome> ReserveAsync(Guid orderId, IReadOnlyList<StockLine> lines, CancellationToken ct) =>
        Task.FromResult(StockAvailable
            ? new ReservationOutcome(true, Guid.NewGuid(), null)
            : new ReservationOutcome(false, null, "One or more products do not have enough stock."));

    public Task CommitAsync(Guid reservationId, CancellationToken ct)
    {
        Committed.Add(reservationId);
        return Task.CompletedTask;
    }

    public Task ReleaseAsync(Guid reservationId, CancellationToken ct)
    {
        Released.Add(reservationId);
        return Task.CompletedTask;
    }

    public Task<PaymentOutcome> ChargeAsync(Guid orderId, decimal amount, string currency, string paymentToken, CancellationToken ct)
    {
        if (PaymentServiceDown)
        {
            throw new HttpRequestException("payment-api unreachable");
        }

        return Task.FromResult(paymentToken == "tok_declined"
            ? new PaymentOutcome(false, Guid.NewGuid(), "Card declined.")
            : new PaymentOutcome(true, Guid.NewGuid(), null));
    }

    public Task RefundAsync(Guid paymentId, string reason, CancellationToken ct)
    {
        Refunded.Add(paymentId);
        return Task.CompletedTask;
    }

    public Task<Guid> CreateShipmentAsync(Guid orderId, ShippingAddress address, CancellationToken ct)
    {
        if (ShippingServiceDown)
        {
            throw new HttpRequestException("shipping-api unreachable");
        }

        var id = Guid.NewGuid();
        Shipments.Add(id);
        return Task.FromResult(id);
    }

    public Task UpdateStatusAsync(Guid shipmentId, string status, string note, CancellationToken ct)
    {
        if (ShippingServiceDown)
        {
            throw new HttpRequestException("shipping-api unreachable");
        }

        ShipmentUpdates.Add((shipmentId, status));
        return Task.CompletedTask;
    }

    public Task SendEmailAsync(string recipient, string subject, string body, Guid correlationId, CancellationToken ct)
    {
        Emails.Add(subject);
        return Task.CompletedTask;
    }

    public Task OrderPaidAsync(Domain.Order order, CancellationToken ct)
    {
        SalesRecorded.Add(order.Id);
        return Task.CompletedTask;
    }

    public Task OrderCancelledAsync(Guid orderId, CancellationToken ct)
    {
        SalesCancelled.Add(orderId);
        return Task.CompletedTask;
    }
}

public sealed class OrderApiFactory : ServiceApiFactory<Program>
{
    public FakeDownstream Downstream { get; } = new();

    protected override void ConfigureTestServices(IServiceCollection services)
    {
        services.AddSingleton<ICartClient>(Downstream);
        services.AddSingleton<IInventoryClient>(Downstream);
        services.AddSingleton<IPaymentClient>(Downstream);
        services.AddSingleton<IShippingClient>(Downstream);
        services.AddSingleton<INotificationClient>(Downstream);
        services.AddSingleton<IReportingClient>(Downstream);
    }
}
