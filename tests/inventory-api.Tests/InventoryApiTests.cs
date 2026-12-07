using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Orbitcart.Inventory.Api.Contracts;
using Orbitcart.Inventory.Api.Data;
using Orbitcart.Inventory.Api.Domain;
using Orbitcart.Inventory.Api.Workers;

namespace Orbitcart.Inventory.Api.Tests;

public sealed class InventoryApiTests(ServiceApiFactory<Program> factory) : IClassFixture<ServiceApiFactory<Program>>
{
    private readonly HttpClient _admin = factory.CreateAdminClient();
    private readonly HttpClient _customer = factory.CreateClientAs(Guid.NewGuid());

    private async Task<Guid> ProductWithStockAsync(int onHand)
    {
        var productId = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await _admin.PutJsonAsync($"/api/stock/{productId}", new { onHand })).StatusCode);
        return productId;
    }

    private async Task<StockResponse> StockAsync(Guid productId) =>
        await (await _customer.GetAsync($"/api/stock/{productId}")).ReadAsAsync<StockResponse>();

    private Task<HttpResponseMessage> ReserveAsync(Guid orderId, params (Guid ProductId, int Quantity)[] lines) =>
        _customer.PostJsonAsync("/api/reservations", new
        {
            orderId,
            lines = lines.Select(l => new { productId = l.ProductId, quantity = l.Quantity }),
        });

    [Fact]
    public async Task Reserve_then_commit_moves_stock_out_of_the_warehouse()
    {
        var productId = await ProductWithStockAsync(10);

        var reserved = await ReserveAsync(Guid.NewGuid(), (productId, 3));
        Assert.Equal(HttpStatusCode.Created, reserved.StatusCode);
        var reservation = await reserved.ReadAsAsync<ReservationResponse>();

        var during = await StockAsync(productId);
        Assert.Equal((10, 3, 7), (during.OnHand, during.Reserved, during.Available));

        Assert.Equal(HttpStatusCode.OK, (await _customer.PostAsync($"/api/reservations/{reservation.Id}/commit", null)).StatusCode);

        var after = await StockAsync(productId);
        Assert.Equal((7, 0, 7), (after.OnHand, after.Reserved, after.Available));
    }

    [Fact]
    public async Task Release_returns_units_and_commit_after_release_conflicts()
    {
        var productId = await ProductWithStockAsync(5);
        var reservation = await (await ReserveAsync(Guid.NewGuid(), (productId, 5))).ReadAsAsync<ReservationResponse>();

        Assert.Equal(HttpStatusCode.OK, (await _customer.PostAsync($"/api/reservations/{reservation.Id}/release", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _customer.PostAsync($"/api/reservations/{reservation.Id}/release", null)).StatusCode); // idempotent
        Assert.Equal(HttpStatusCode.Conflict, (await _customer.PostAsync($"/api/reservations/{reservation.Id}/commit", null)).StatusCode);

        Assert.Equal(5, (await StockAsync(productId)).Available);
    }

    [Fact]
    public async Task Insufficient_stock_reserves_nothing_and_lists_shortages()
    {
        var plenty = await ProductWithStockAsync(10);
        var scarce = await ProductWithStockAsync(1);

        var response = await ReserveAsync(Guid.NewGuid(), (plenty, 2), (scarce, 2));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("shortages", await response.Content.ReadAsStringAsync());
        Assert.Equal(0, (await StockAsync(plenty)).Reserved); // all or nothing
    }

    [Fact]
    public async Task Reserving_twice_for_the_same_order_is_idempotent()
    {
        var productId = await ProductWithStockAsync(10);
        var orderId = Guid.NewGuid();

        var first = await (await ReserveAsync(orderId, (productId, 4))).ReadAsAsync<ReservationResponse>();
        var second = await ReserveAsync(orderId, (productId, 4));

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(first.Id, (await second.ReadAsAsync<ReservationResponse>()).Id);
        Assert.Equal(4, (await StockAsync(productId)).Reserved);
    }

    [Fact]
    public async Task Duplicate_lines_for_one_product_are_merged()
    {
        var productId = await ProductWithStockAsync(10);
        var reservation = await (await ReserveAsync(Guid.NewGuid(), (productId, 2), (productId, 3))).ReadAsAsync<ReservationResponse>();

        Assert.Single(reservation.Lines);
        Assert.Equal(5, reservation.Lines[0].Quantity);
    }

    [Fact]
    public async Task Stock_cannot_be_set_below_reserved_units()
    {
        var productId = await ProductWithStockAsync(10);
        await ReserveAsync(Guid.NewGuid(), (productId, 6));

        Assert.Equal(HttpStatusCode.Conflict, (await _admin.PutJsonAsync($"/api/stock/{productId}", new { onHand = 5 })).StatusCode);
    }

    [Fact]
    public async Task Expired_reservations_are_released_by_the_worker()
    {
        var productId = await ProductWithStockAsync(3);
        var reservation = await (await ReserveAsync(Guid.NewGuid(), (productId, 3))).ReadAsAsync<ReservationResponse>();

        await factory.WithDbAsync<InventoryDbContext>(async db =>
        {
            var stored = await db.Reservations.SingleAsync(r => r.Id == reservation.Id);
            stored.ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        });

        var worker = factory.Services.GetServices<IHostedService>().OfType<ReservationExpiryWorker>().Single();
        Assert.True(await worker.ReleaseExpiredAsync(CancellationToken.None) >= 1);

        Assert.Equal(3, (await StockAsync(productId)).Available);
        var after = await (await _customer.GetAsync($"/api/reservations/{reservation.Id}")).ReadAsAsync<ReservationResponse>();
        Assert.Equal(ReservationStatus.Released, after.Status);
    }

    [Fact]
    public async Task Reservations_require_authentication()
    {
        var response = await factory.CreateClient().PostJsonAsync("/api/reservations", new { orderId = Guid.NewGuid(), lines = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
