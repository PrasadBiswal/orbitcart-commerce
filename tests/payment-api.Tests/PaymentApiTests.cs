using Orbitcart.Payment.Api.Contracts;
using Orbitcart.Payment.Api.Domain;

namespace Orbitcart.Payment.Api.Tests;

public sealed class PaymentApiTests(ServiceApiFactory<Program> factory) : IClassFixture<ServiceApiFactory<Program>>
{
    private readonly Guid _customerId = Guid.NewGuid();

    private HttpClient Customer => factory.CreateClientAs(_customerId);

    private Task<HttpResponseMessage> ChargeAsync(Guid orderId, decimal amount = 120m, string token = "tok_visa") =>
        Customer.PostJsonAsync("/api/payments", new { orderId, amount, currency = "AUD", paymentToken = token });

    [Fact]
    public async Task Valid_token_is_charged()
    {
        var response = await ChargeAsync(Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var payment = await response.ReadAsAsync<PaymentResponse>();
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.StartsWith("sim_", payment.ProviderReference);
        Assert.Equal(_customerId, payment.CustomerId);
    }

    [Theory]
    [InlineData("tok_declined")]
    [InlineData("tok_insufficient_funds")]
    [InlineData("not-a-token")]
    public async Task Declined_or_invalid_tokens_are_recorded_as_declined(string token)
    {
        var payment = await (await ChargeAsync(Guid.NewGuid(), token: token)).ReadAsAsync<PaymentResponse>();

        Assert.Equal(PaymentStatus.Declined, payment.Status);
        Assert.NotNull(payment.FailureReason);
    }

    [Fact]
    public async Task Charging_the_same_order_twice_does_not_charge_again()
    {
        var orderId = Guid.NewGuid();
        var first = await (await ChargeAsync(orderId)).ReadAsAsync<PaymentResponse>();

        var retry = await ChargeAsync(orderId);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(first.Id, (await retry.ReadAsAsync<PaymentResponse>()).Id);

        Assert.Equal(HttpStatusCode.Conflict, (await ChargeAsync(orderId, amount: 99m)).StatusCode);
    }

    [Fact]
    public async Task Partial_then_full_refund()
    {
        var payment = await (await ChargeAsync(Guid.NewGuid(), amount: 100m)).ReadAsAsync<PaymentResponse>();

        var partial = await (await Customer.PostJsonAsync($"/api/payments/{payment.Id}/refunds", new { amount = 30m, reason = "Damaged item" }))
            .ReadAsAsync<PaymentResponse>();
        Assert.Equal(PaymentStatus.PartiallyRefunded, partial.Status);

        var rest = await (await Customer.PostJsonAsync($"/api/payments/{payment.Id}/refunds", new { reason = "Order cancelled" }))
            .ReadAsAsync<PaymentResponse>();
        Assert.Equal(PaymentStatus.Refunded, rest.Status);
        Assert.Equal(100m, rest.RefundedAmount);
        Assert.Equal(2, rest.Refunds.Count);

        var tooMuch = await Customer.PostJsonAsync($"/api/payments/{payment.Id}/refunds", new { amount = 1m, reason = "Again" });
        Assert.Equal(HttpStatusCode.Conflict, tooMuch.StatusCode);
    }

    [Fact]
    public async Task Declined_payment_cannot_be_refunded()
    {
        var payment = await (await ChargeAsync(Guid.NewGuid(), token: "tok_declined")).ReadAsAsync<PaymentResponse>();
        var refund = await Customer.PostJsonAsync($"/api/payments/{payment.Id}/refunds", new { reason = "x" });
        Assert.Equal(HttpStatusCode.Conflict, refund.StatusCode);
    }

    [Fact]
    public async Task Other_customers_cannot_see_the_payment_but_admin_can()
    {
        var orderId = Guid.NewGuid();
        await ChargeAsync(orderId);

        Assert.Equal(HttpStatusCode.NotFound, (await factory.CreateClientAs(Guid.NewGuid()).GetAsync($"/api/payments/by-order/{orderId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateAdminClient().GetAsync($"/api/payments/by-order/{orderId}")).StatusCode);
    }
}
