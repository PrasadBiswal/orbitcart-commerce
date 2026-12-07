using System.Diagnostics.Metrics;

namespace Orbitcart.Order.Api.Application;

/// <summary>Business metrics exported on /metrics (used for dashboards and canary analysis).</summary>
public sealed class OrderMetrics
{
    public const string MeterName = "Orbitcart.Orders";

    private readonly Counter<long> _placed;
    private readonly Counter<long> _paymentFailed;
    private readonly Counter<long> _rejected;
    private readonly Counter<long> _cancelled;
    private readonly Histogram<double> _orderValue;

    public OrderMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create(MeterName);
        _placed = meter.CreateCounter<long>("orbitcart.orders.placed", description: "Orders paid successfully");
        _paymentFailed = meter.CreateCounter<long>("orbitcart.orders.payment_failed", description: "Checkouts whose payment failed");
        _rejected = meter.CreateCounter<long>("orbitcart.orders.rejected", description: "Checkouts rejected before an order was created");
        _cancelled = meter.CreateCounter<long>("orbitcart.orders.cancelled", description: "Orders cancelled");
        _orderValue = meter.CreateHistogram<double>("orbitcart.orders.value", unit: "{currency}", description: "Total value of paid orders");
    }

    public void OrderPlaced(decimal total, string currency)
    {
        var tag = new KeyValuePair<string, object?>("currency", currency);
        _placed.Add(1, tag);
        _orderValue.Record((double)total, tag);
    }

    public void PaymentFailed() => _paymentFailed.Add(1);

    public void Rejected(string reason) => _rejected.Add(1, new KeyValuePair<string, object?>("reason", reason));

    public void Cancelled() => _cancelled.Add(1);
}
