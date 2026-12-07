using System.Security.Cryptography;

namespace Orbitcart.Order.Api.Domain;

public enum OrderStatus
{
    Pending,
    Paid,
    PaymentFailed,
    Shipped,
    Delivered,
    Cancelled,
}

public sealed record OrderLineInput(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity);

public sealed class Order
{
    public const decimal FreeShippingThreshold = 100m;
    public const decimal FlatShippingFee = 9.95m;

    /// <summary>The order status workflow. Anything not listed here is rejected.</summary>
    private static readonly Dictionary<OrderStatus, OrderStatus[]> Transitions = new()
    {
        [OrderStatus.Pending] = [OrderStatus.Paid, OrderStatus.PaymentFailed, OrderStatus.Cancelled],
        [OrderStatus.Paid] = [OrderStatus.Shipped, OrderStatus.Cancelled],
        [OrderStatus.Shipped] = [OrderStatus.Delivered],
        [OrderStatus.PaymentFailed] = [],
        [OrderStatus.Delivered] = [],
        [OrderStatus.Cancelled] = [],
    };

    public Guid Id { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public Guid CustomerId { get; set; }
    public string? CustomerEmail { get; set; }
    public OrderStatus Status { get; set; }
    public decimal Subtotal { get; set; }
    public decimal ShippingFee { get; set; }
    public decimal Total { get; set; }
    public string Currency { get; set; } = "AUD";
    public ShippingAddress ShippingAddress { get; set; } = new();
    public Guid? ReservationId { get; set; }
    public Guid? PaymentId { get; set; }
    public Guid? ShipmentId { get; set; }
    public string? FailureReason { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public List<OrderLine> Lines { get; } = [];
    public List<OrderStatusChange> History { get; } = [];

    public static Order Place(
        Guid id, Guid customerId, string? customerEmail, IEnumerable<OrderLineInput> lines, string currency,
        ShippingAddress address, DateTime now)
    {
        var order = new Order
        {
            Id = id,
            OrderNumber = NewOrderNumber(now),
            CustomerId = customerId,
            CustomerEmail = customerEmail,
            Status = OrderStatus.Pending,
            Currency = currency,
            ShippingAddress = address,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
        };

        foreach (var line in lines)
        {
            order.Lines.Add(new OrderLine
            {
                OrderId = id,
                ProductId = line.ProductId,
                ProductName = line.ProductName,
                UnitPrice = line.UnitPrice,
                Quantity = line.Quantity,
                LineTotal = line.UnitPrice * line.Quantity,
            });
        }

        if (order.Lines.Count == 0)
        {
            throw new InvalidOperationException("An order needs at least one line.");
        }

        order.Subtotal = order.Lines.Sum(l => l.LineTotal);
        order.ShippingFee = order.Subtotal >= FreeShippingThreshold ? 0m : FlatShippingFee;
        order.Total = order.Subtotal + order.ShippingFee;
        order.History.Add(new OrderStatusChange { OrderId = id, ToStatus = OrderStatus.Pending, Reason = "Order placed", ChangedAtUtc = now });
        return order;
    }

    public bool CanTransitionTo(OrderStatus next) => Transitions[Status].Contains(next);

    public void TransitionTo(OrderStatus next, string? reason, DateTime now)
    {
        if (!CanTransitionTo(next))
        {
            throw new InvalidOperationException($"Order {OrderNumber} cannot go from {Status} to {next}.");
        }

        History.Add(new OrderStatusChange { OrderId = Id, FromStatus = Status, ToStatus = next, Reason = reason, ChangedAtUtc = now });
        Status = next;
        UpdatedAtUtc = now;
    }

    /// <summary>e.g. OC-20261206-K7Q2MX (no 0/O/1/I to avoid confusion when read over the phone).</summary>
    private static string NewOrderNumber(DateTime now) =>
        $"OC-{now:yyyyMMdd}-{RandomNumberGenerator.GetString("ABCDEFGHJKLMNPQRSTUVWXYZ23456789", 6)}";
}

/// <summary>Delivery address snapshot taken at checkout (owned type, stored in the Orders table).</summary>
public sealed class ShippingAddress
{
    public string RecipientName { get; set; } = string.Empty;
    public string Line1 { get; set; } = string.Empty;
    public string? Line2 { get; set; }
    public string City { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string PostalCode { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
}

public sealed class OrderLine
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public decimal LineTotal { get; set; }
}

/// <summary>Audit trail of every status change.</summary>
public sealed class OrderStatusChange
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public OrderStatus? FromStatus { get; set; }
    public OrderStatus ToStatus { get; set; }
    public string? Reason { get; set; }
    public DateTime ChangedAtUtc { get; set; }
}
