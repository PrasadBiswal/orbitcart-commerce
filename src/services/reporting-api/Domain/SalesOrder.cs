namespace Orbitcart.Reporting.Api.Domain;

/// <summary>
/// Read model (fact table) built from order events. Reporting never queries OrderDb:
/// order-api pushes "order paid" / "order cancelled" events here.
/// </summary>
public sealed class SalesOrder
{
    public Guid OrderId { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public Guid CustomerId { get; set; }
    public DateTime OrderedAtUtc { get; set; }

    /// <summary>Calendar day (UTC) used to group daily reports and indexed for range queries.</summary>
    public DateOnly OrderDate { get; set; }

    public decimal Total { get; set; }
    public string Currency { get; set; } = "AUD";
    public int ItemCount { get; set; }
    public bool IsCancelled { get; set; }
    public DateTime RecordedAtUtc { get; set; }
    public DateTime? CancelledAtUtc { get; set; }
    public List<SalesOrderLine> Lines { get; } = [];
}

public sealed class SalesOrderLine
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public SalesOrder? Order { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal LineTotal { get; set; }
}
