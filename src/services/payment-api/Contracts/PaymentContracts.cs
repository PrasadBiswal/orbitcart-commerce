using System.ComponentModel.DataAnnotations;
using Orbitcart.BuildingBlocks.Validation;
using Orbitcart.Payment.Api.Domain;

namespace Orbitcart.Payment.Api.Contracts;

public sealed record ChargeRequest
{
    [NotEmptyGuid]
    public Guid OrderId { get; init; }

    [Range(typeof(decimal), "0.01", "1000000")]
    public decimal Amount { get; init; }

    [Required, RegularExpression("^[A-Za-z]{3}$", ErrorMessage = "Currency must be a 3-letter ISO code.")]
    public string Currency { get; init; } = "AUD";

    /// <summary>Token from the payment provider's client SDK. Raw card numbers never reach Orbitcart.</summary>
    [Required, MaxLength(100)]
    public string PaymentToken { get; init; } = string.Empty;
}

public sealed record RefundRequest
{
    /// <summary>Null = refund everything still refundable.</summary>
    [Range(typeof(decimal), "0.01", "1000000")]
    public decimal? Amount { get; init; }

    [Required, MaxLength(200)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record RefundResponse(Guid Id, decimal Amount, string Reason, DateTime CreatedAtUtc);

public sealed record PaymentResponse(
    Guid Id, Guid OrderId, Guid CustomerId, decimal Amount, string Currency, PaymentStatus Status,
    string? ProviderReference, string? FailureReason, decimal RefundedAmount, DateTime CreatedAtUtc,
    IReadOnlyList<RefundResponse> Refunds)
{
    public static PaymentResponse From(Domain.Payment p) =>
        new(p.Id, p.OrderId, p.CustomerId, p.Amount, p.Currency, p.Status, p.ProviderReference, p.FailureReason,
            p.RefundedAmount, p.CreatedAtUtc,
            p.Refunds.OrderBy(r => r.CreatedAtUtc).Select(r => new RefundResponse(r.Id, r.Amount, r.Reason, r.CreatedAtUtc)).ToList());
}
