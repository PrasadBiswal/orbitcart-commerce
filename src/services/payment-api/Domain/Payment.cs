namespace Orbitcart.Payment.Api.Domain;

public enum PaymentStatus
{
    Succeeded,
    Declined,
    PartiallyRefunded,
    Refunded,
}

/// <summary>One payment per order (OrderId is unique), which makes "charge" safe to retry.</summary>
public sealed class Payment
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public Guid CustomerId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "AUD";
    public PaymentStatus Status { get; set; }
    public string? ProviderReference { get; set; }
    public string? FailureReason { get; set; }
    public decimal RefundedAmount { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<Refund> Refunds { get; } = [];

    public decimal RefundableAmount => Status is PaymentStatus.Succeeded or PaymentStatus.PartiallyRefunded
        ? Amount - RefundedAmount
        : 0m;

    public Refund AddRefund(decimal amount, string reason, DateTime now)
    {
        if (amount <= 0 || amount > RefundableAmount)
        {
            throw new InvalidOperationException($"Refund must be between 0.01 and {RefundableAmount}.");
        }

        var refund = new Refund { PaymentId = Id, Amount = amount, Reason = reason, CreatedAtUtc = now };
        Refunds.Add(refund);
        RefundedAmount += amount;
        Status = RefundedAmount == Amount ? PaymentStatus.Refunded : PaymentStatus.PartiallyRefunded;
        UpdatedAtUtc = now;
        return refund;
    }
}

public sealed class Refund
{
    public Guid Id { get; set; }
    public Guid PaymentId { get; set; }
    public decimal Amount { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
}
