using Orbitcart.Shipping.Api.Contracts;
using Orbitcart.Shipping.Api.Domain;

namespace Orbitcart.Shipping.Api.Tests;

public sealed class ShippingApiTests(ServiceApiFactory<Program> factory) : IClassFixture<ServiceApiFactory<Program>>
{
    private readonly Guid _customerId = Guid.NewGuid();
    private readonly HttpClient _admin = factory.CreateAdminClient();

    private HttpClient Customer => factory.CreateClientAs(_customerId);

    private static object Address => new
    {
        recipientName = "Jane Citizen",
        line1 = "1 George St",
        city = "Sydney",
        state = "NSW",
        postalCode = "2000",
        country = "AU",
    };

    private async Task<ShipmentResponse> CreateAsync(Guid? orderId = null)
    {
        var response = await Customer.PostJsonAsync("/api/shipments", new { orderId = orderId ?? Guid.NewGuid(), address = Address });
        Assert.True(response.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK, $"Unexpected {response.StatusCode}");
        return await response.ReadAsAsync<ShipmentResponse>();
    }

    [Fact]
    public async Task Creating_a_shipment_assigns_tracking_number_and_first_event()
    {
        var shipment = await CreateAsync();

        Assert.Matches("^ORB[0-9]{12}$", shipment.TrackingNumber);
        Assert.Equal(ShipmentStatus.Created, shipment.Status);
        Assert.Single(shipment.Events);
        Assert.Equal("AusPost", shipment.Carrier);
    }

    [Fact]
    public async Task Create_is_idempotent_per_order()
    {
        var orderId = Guid.NewGuid();
        var first = await CreateAsync(orderId);
        var second = await CreateAsync(orderId);
        Assert.Equal(first.Id, second.Id);
    }

    [Fact]
    public async Task Status_only_moves_forward()
    {
        var shipment = await CreateAsync();

        var inTransit = await _admin.PostJsonAsync($"/api/shipments/{shipment.Id}/events", new { status = "InTransit", location = "Sydney DC" });
        Assert.Equal(HttpStatusCode.OK, inTransit.StatusCode);

        var backwards = await _admin.PostJsonAsync($"/api/shipments/{shipment.Id}/events", new { status = "Created" });
        Assert.Equal(HttpStatusCode.Conflict, backwards.StatusCode);

        var delivered = await (await _admin.PostJsonAsync($"/api/shipments/{shipment.Id}/events", new { status = "Delivered" }))
            .ReadAsAsync<ShipmentResponse>();
        Assert.Equal(ShipmentStatus.Delivered, delivered.Status);
        Assert.NotNull(delivered.DeliveredAtUtc);
        Assert.Equal(3, delivered.Events.Count);
    }

    [Fact]
    public async Task Public_tracking_hides_the_address()
    {
        var shipment = await CreateAsync();

        var response = await factory.CreateClient().GetAsync($"/api/shipments/track/{shipment.TrackingNumber}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("George St", body);
        Assert.Contains(shipment.TrackingNumber, body);
    }

    [Fact]
    public async Task Customers_cannot_update_status_or_see_other_customers_shipments()
    {
        var shipment = await CreateAsync();

        Assert.Equal(HttpStatusCode.Forbidden,
            (await Customer.PostJsonAsync($"/api/shipments/{shipment.Id}/events", new { status = "Delivered" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await factory.CreateClientAs(Guid.NewGuid()).GetAsync($"/api/shipments/{shipment.Id}")).StatusCode);
    }

    [Fact]
    public async Task Missing_address_returns_400()
    {
        var response = await Customer.PostJsonAsync("/api/shipments", new { orderId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
