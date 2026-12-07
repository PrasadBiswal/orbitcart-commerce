using Orbitcart.BuildingBlocks.Paging;
using Orbitcart.Order.Api.Clients;
using Orbitcart.Order.Api.Contracts;
using Orbitcart.Order.Api.Domain;

namespace Orbitcart.Order.Api.Tests;

public sealed class OrderStatusRulesTests
{
    private static Domain.Order NewOrder() => Domain.Order.Place(
        Guid.NewGuid(), Guid.NewGuid(), "a@test.local",
        [new OrderLineInput(Guid.NewGuid(), "Kettle", 40m, 2)],
        "AUD", new ShippingAddress(), DateTime.UtcNow);

    [Fact]
    public void Totals_include_flat_shipping_below_threshold_and_free_above()
    {
        var small = NewOrder();
        Assert.Equal((80m, 9.95m, 89.95m), (small.Subtotal, small.ShippingFee, small.Total));

        var big = Domain.Order.Place(Guid.NewGuid(), Guid.NewGuid(), null,
            [new OrderLineInput(Guid.NewGuid(), "TV", 100m, 1)], "AUD", new ShippingAddress(), DateTime.UtcNow);
        Assert.Equal(0m, big.ShippingFee);
    }

    [Theory]
    [InlineData(OrderStatus.Pending, OrderStatus.Shipped)]
    [InlineData(OrderStatus.PaymentFailed, OrderStatus.Paid)]
    [InlineData(OrderStatus.Delivered, OrderStatus.Cancelled)]
    public void Invalid_transitions_are_rejected(OrderStatus from, OrderStatus to)
    {
        var order = NewOrder();
        order.Status = from;
        Assert.False(order.CanTransitionTo(to));
        Assert.Throws<InvalidOperationException>(() => order.TransitionTo(to, null, DateTime.UtcNow));
    }

    [Fact]
    public void Every_transition_is_recorded_in_history()
    {
        var order = NewOrder();
        order.TransitionTo(OrderStatus.Paid, "paid", DateTime.UtcNow);
        order.TransitionTo(OrderStatus.Shipped, "shipped", DateTime.UtcNow);

        Assert.Equal([OrderStatus.Pending, OrderStatus.Paid, OrderStatus.Shipped], order.History.Select(h => h.ToStatus));
        Assert.Matches("^OC-[0-9]{8}-[A-Z2-9]{6}$", order.OrderNumber);
    }
}

public sealed class OrderApiTests : IClassFixture<OrderApiFactory>
{
    private readonly OrderApiFactory _factory;
    private readonly FakeDownstream _downstream;
    private readonly Guid _customerId = Guid.NewGuid();
    private readonly HttpClient _customer;

    public OrderApiTests(OrderApiFactory factory)
    {
        _factory = factory;
        _downstream = factory.Downstream;
        _downstream.Reset(); // tests in one class run sequentially, so the shared fake can be reset per test
        _customer = factory.CreateClientAs(_customerId, email: "jane@test.local");
    }

    private static object Checkout(string token = "tok_visa") => new
    {
        shippingAddress = new
        {
            recipientName = "Jane Citizen",
            line1 = "1 George St",
            city = "Sydney",
            state = "NSW",
            postalCode = "2000",
            country = "AU",
        },
        paymentToken = token,
    };

    private void CartWith(decimal unitPrice, int quantity) =>
        _downstream.CartItems.Add(new CartLine(Guid.NewGuid(), "Kettle", unitPrice, quantity));

    private async Task<OrderResponse> PlaceAsync(string token = "tok_visa")
    {
        var response = await _customer.PostJsonAsync("/api/orders", Checkout(token));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadAsAsync<OrderResponse>();
    }

    [Fact]
    public async Task Successful_checkout_pays_commits_stock_clears_cart_ships_emails_and_reports()
    {
        CartWith(25m, 2);

        var order = await PlaceAsync();

        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(59.95m, order.Total); // 50 + 9.95 shipping
        Assert.NotNull(order.PaymentId);
        Assert.NotNull(order.ShipmentId);
        Assert.Single(_downstream.Committed);
        Assert.True(_downstream.CartCleared);
        Assert.Contains(_downstream.Emails, s => s.Contains(order.OrderNumber));
        Assert.Contains(order.Id, _downstream.SalesRecorded);
        Assert.Equal([OrderStatus.Pending, OrderStatus.Paid], order.History.Select(h => h.To));
    }

    [Fact]
    public async Task Empty_cart_returns_400()
    {
        var response = await _customer.PostJsonAsync("/api/orders", Checkout());
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Out_of_stock_returns_409_and_creates_no_order()
    {
        CartWith(10m, 1);
        _downstream.StockAvailable = false;

        var response = await _customer.PostJsonAsync("/api/orders", Checkout());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var mine = await (await _customer.GetAsync("/api/orders")).ReadAsAsync<PagedResult<OrderSummaryResponse>>();
        Assert.Equal(0, mine.TotalCount);
    }

    [Fact]
    public async Task Declined_payment_releases_stock_and_keeps_the_cart()
    {
        CartWith(10m, 1);

        var order = await PlaceAsync("tok_declined");

        Assert.Equal(OrderStatus.PaymentFailed, order.Status);
        Assert.Equal("Card declined.", order.FailureReason);
        Assert.Single(_downstream.Released);
        Assert.Empty(_downstream.Committed);
        Assert.False(_downstream.CartCleared);
        Assert.Empty(_downstream.SalesRecorded);
    }

    [Fact]
    public async Task Payment_service_outage_fails_the_order_safely()
    {
        CartWith(10m, 1);
        _downstream.PaymentServiceDown = true;

        var order = await PlaceAsync();

        Assert.Equal(OrderStatus.PaymentFailed, order.Status);
        Assert.Single(_downstream.Released);
    }

    [Fact]
    public async Task Shipping_outage_after_payment_does_not_undo_the_paid_order()
    {
        CartWith(10m, 1);
        _downstream.ShippingServiceDown = true;

        var order = await PlaceAsync();

        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Null(order.ShipmentId);
    }

    [Fact]
    public async Task Cancelling_a_paid_order_refunds_and_reports_and_cannot_repeat()
    {
        CartWith(30m, 1);
        var order = await PlaceAsync();

        var cancel = await _customer.PostJsonAsync($"/api/orders/{order.Id}/cancel", new { reason = "Changed my mind" });
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        Assert.Equal(OrderStatus.Cancelled, (await cancel.ReadAsAsync<OrderResponse>()).Status);
        Assert.Contains(order.PaymentId!.Value, _downstream.Refunded);
        Assert.Contains(order.Id, _downstream.SalesCancelled);

        var again = await _customer.PostJsonAsync($"/api/orders/{order.Id}/cancel", new { });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Admin_moves_order_through_fulfilment_and_customer_cannot()
    {
        CartWith(30m, 1);
        var order = await PlaceAsync();
        var admin = _factory.CreateAdminClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await _customer.PatchJsonAsync($"/api/orders/{order.Id}/status", new { status = "Shipped" })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PatchJsonAsync($"/api/orders/{order.Id}/status", new { status = "Shipped" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchJsonAsync($"/api/orders/{order.Id}/status", new { status = "Delivered" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PatchJsonAsync($"/api/orders/{order.Id}/status", new { status = "Shipped" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PatchJsonAsync($"/api/orders/{order.Id}/status", new { status = "Paid" })).StatusCode);

        // A delivered order can no longer be cancelled
        Assert.Equal(HttpStatusCode.Conflict, (await _customer.PostJsonAsync($"/api/orders/{order.Id}/cancel", new { })).StatusCode);
    }

    [Fact]
    public async Task Fulfilment_updates_the_shipment_in_step_with_the_order()
    {
        CartWith(30m, 1);
        var order = await PlaceAsync();
        var admin = _factory.CreateAdminClient();

        await admin.PatchJsonAsync($"/api/orders/{order.Id}/status", new { status = "Shipped" });
        await admin.PatchJsonAsync($"/api/orders/{order.Id}/status", new { status = "Delivered" });

        var shipmentId = order.ShipmentId!.Value;
        Assert.Equal([(shipmentId, "InTransit"), (shipmentId, "Delivered")], _downstream.ShipmentUpdates);
    }

    [Fact]
    public async Task Shipping_outage_leaves_the_order_unchanged_so_admin_can_retry()
    {
        CartWith(30m, 1);
        var order = await PlaceAsync();
        var admin = _factory.CreateAdminClient();
        _downstream.ShippingServiceDown = true;

        var failed = await admin.PatchJsonAsync($"/api/orders/{order.Id}/status", new { status = "Shipped" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        var unchanged = await (await admin.GetAsync($"/api/orders/{order.Id}")).ReadAsAsync<OrderResponse>();
        Assert.Equal(OrderStatus.Paid, unchanged.Status);

        _downstream.ShippingServiceDown = false;
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchJsonAsync($"/api/orders/{order.Id}/status", new { status = "Shipped" })).StatusCode);
    }

    [Fact]
    public async Task Order_without_a_shipment_cannot_be_marked_shipped()
    {
        CartWith(10m, 1);
        _downstream.ShippingServiceDown = true;
        var order = await PlaceAsync(); // paid, but the shipment could not be created
        _downstream.ShippingServiceDown = false;

        var response = await _factory.CreateAdminClient().PatchJsonAsync($"/api/orders/{order.Id}/status", new { status = "Shipped" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(_downstream.ShipmentUpdates);
    }

    [Fact]
    public async Task Orders_are_private_to_their_customer()
    {
        CartWith(10m, 1);
        var order = await PlaceAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await _factory.CreateClientAs(Guid.NewGuid()).GetAsync($"/api/orders/{order.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _factory.CreateAdminClient().GetAsync($"/api/orders/{order.Id}")).StatusCode);

        var mine = await (await _customer.GetAsync("/api/orders")).ReadAsAsync<PagedResult<OrderSummaryResponse>>();
        Assert.Equal(1, mine.TotalCount);
    }

    [Fact]
    public async Task Checkout_without_address_returns_400()
    {
        CartWith(10m, 1);
        var response = await _customer.PostJsonAsync("/api/orders", new { paymentToken = "tok_visa" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
