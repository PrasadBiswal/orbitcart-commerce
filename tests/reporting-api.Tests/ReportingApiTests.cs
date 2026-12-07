using Orbitcart.Reporting.Api.Contracts;

namespace Orbitcart.Reporting.Api.Tests;

/// <summary>Each test uses its own far-away date range, so tests sharing the in-memory database never overlap.</summary>
public sealed class ReportingApiTests(ServiceApiFactory<Program> factory) : IClassFixture<ServiceApiFactory<Program>>
{
    private readonly HttpClient _orderService = factory.CreateClientAs(Guid.NewGuid());
    private readonly HttpClient _admin = factory.CreateAdminClient();

    private static readonly Guid Kettle = Guid.NewGuid();
    private static readonly Guid Toaster = Guid.NewGuid();

    private async Task<Guid> PaidAsync(DateTime at, params (Guid ProductId, string Name, int Qty, decimal Total)[] lines)
    {
        var orderId = Guid.NewGuid();
        var response = await _orderService.PostJsonAsync("/api/events/order-paid", new
        {
            orderId,
            orderNumber = $"OC-{orderId:N}"[..20],
            customerId = Guid.NewGuid(),
            orderedAtUtc = at,
            total = lines.Sum(l => l.Total),
            currency = "AUD",
            lines = lines.Select(l => new { productId = l.ProductId, productName = l.Name, quantity = l.Qty, lineTotal = l.Total }),
        });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return orderId;
    }

    [Fact]
    public async Task Daily_sales_group_by_day_and_exclude_cancelled_orders()
    {
        var day1 = new DateTime(2020, 3, 1, 9, 0, 0, DateTimeKind.Utc);
        var day2 = day1.AddDays(1);
        await PaidAsync(day1, (Kettle, "Kettle", 2, 50m));
        await PaidAsync(day1.AddHours(5), (Toaster, "Toaster", 1, 40m));
        var cancelled = await PaidAsync(day2, (Kettle, "Kettle", 1, 25m));
        await _orderService.PostJsonAsync("/api/events/order-cancelled", new { orderId = cancelled });

        var rows = await (await _admin.GetAsync("/api/reports/daily-sales?from=2020-03-01&to=2020-03-02")).ReadAsAsync<List<DailySales>>();

        var single = Assert.Single(rows);
        Assert.Equal(new DateOnly(2020, 3, 1), single.Date);
        Assert.Equal((2, 3, 90m), (single.Orders, single.Items, single.Revenue));
    }

    [Fact]
    public async Task Duplicate_events_are_counted_once()
    {
        var at = new DateTime(2020, 6, 10, 12, 0, 0, DateTimeKind.Utc);
        var orderId = Guid.NewGuid();
        var body = new
        {
            orderId,
            orderNumber = "OC-DUPLICATE",
            customerId = Guid.NewGuid(),
            orderedAtUtc = at,
            total = 10m,
            currency = "AUD",
            lines = new[] { new { productId = Kettle, productName = "Kettle", quantity = 1, lineTotal = 10m } },
        };

        await _orderService.PostJsonAsync("/api/events/order-paid", body);
        await _orderService.PostJsonAsync("/api/events/order-paid", body);

        var summary = await (await _admin.GetAsync("/api/reports/summary?from=2020-06-10&to=2020-06-10")).ReadAsAsync<SalesSummary>();
        Assert.Equal(1, summary.Orders);
        Assert.Equal(10m, summary.Revenue);
    }

    [Fact]
    public async Task Top_products_are_ranked_by_revenue()
    {
        var at = new DateTime(2020, 9, 5, 8, 0, 0, DateTimeKind.Utc);
        await PaidAsync(at, (Kettle, "Kettle", 1, 30m), (Toaster, "Toaster", 1, 80m));
        await PaidAsync(at, (Kettle, "Kettle", 2, 60m));

        var top = await (await _admin.GetAsync("/api/reports/top-products?from=2020-09-05&to=2020-09-05&top=5")).ReadAsAsync<List<TopProduct>>();

        Assert.Equal(["Kettle", "Toaster"], top.Select(p => p.ProductName));
        Assert.Equal((3, 90m), (top[0].Quantity, top[0].Revenue));
    }

    [Fact]
    public async Task Summary_includes_average_order_value_and_cancellations()
    {
        var at = new DateTime(2020, 11, 20, 8, 0, 0, DateTimeKind.Utc);
        await PaidAsync(at, (Kettle, "Kettle", 1, 100m));
        await PaidAsync(at, (Toaster, "Toaster", 1, 50m));
        var cancelled = await PaidAsync(at, (Toaster, "Toaster", 1, 999m));
        await _orderService.PostJsonAsync("/api/events/order-cancelled", new { orderId = cancelled });

        var summary = await (await _admin.GetAsync("/api/reports/summary?from=2020-11-20&to=2020-11-20")).ReadAsAsync<SalesSummary>();

        Assert.Equal((2, 1, 150m, 75m), (summary.Orders, summary.CancelledOrders, summary.Revenue, summary.AverageOrderValue));
    }

    [Fact]
    public async Task Invalid_range_returns_400_and_reports_require_admin()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync("/api/reports/summary?from=2021-01-02&to=2021-01-01")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync("/api/reports/summary?from=2019-01-01&to=2021-01-01")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _orderService.GetAsync("/api/reports/summary")).StatusCode);
    }
}
