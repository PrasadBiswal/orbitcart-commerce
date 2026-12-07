namespace Orbitcart.Payment.Api.Gateway;

public sealed record GatewayResult(bool Approved, string? Reference, string? DeclineReason);

/// <summary>The external card processor. Swap for a real provider (Stripe, Adyen...) behind this interface.</summary>
public interface IPaymentGateway
{
    Task<GatewayResult> ChargeAsync(decimal amount, string currency, string paymentToken, CancellationToken ct);
}

/// <summary>
/// Deterministic fake processor (no card data ever reaches Orbitcart; the client sends a token):
/// <list type="bullet">
/// <item><c>tok_declined</c> → declined</item>
/// <item><c>tok_insufficient_funds</c> → declined</item>
/// <item>any other <c>tok_*</c> (e.g. tok_visa) → approved</item>
/// <item>anything else → invalid token</item>
/// </list>
/// </summary>
public sealed class SimulatedPaymentGateway : IPaymentGateway
{
    public Task<GatewayResult> ChargeAsync(decimal amount, string currency, string paymentToken, CancellationToken ct)
    {
        var result = paymentToken switch
        {
            "tok_declined" => new GatewayResult(false, null, "Card declined."),
            "tok_insufficient_funds" => new GatewayResult(false, null, "Insufficient funds."),
            _ when paymentToken.StartsWith("tok_", StringComparison.Ordinal) =>
                new GatewayResult(true, $"sim_{Guid.NewGuid():N}"[..20], null),
            _ => new GatewayResult(false, null, "Invalid payment token."),
        };
        return Task.FromResult(result);
    }
}
