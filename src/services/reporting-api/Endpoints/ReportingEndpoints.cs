using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Auth;
using Orbitcart.BuildingBlocks.Validation;
using Orbitcart.Reporting.Api.Contracts;
using Orbitcart.Reporting.Api.Data;
using Orbitcart.Reporting.Api.Domain;

namespace Orbitcart.Reporting.Api.Endpoints;

public static class ReportingEndpoints
{
    private const int DefaultRangeDays = 30;
    private const int MaxRangeDays = 366;

    /// <summary>Event intake from order-api. Idempotent, so retries never double-count sales.</summary>
    public static IEndpointRouteBuilder MapEventEndpoints(this IEndpointRouteBuilder app)
    {
        var events = app.MapGroup("/api/events").WithTags("Events").RequireAuthorization();
        events.MapPost("/order-paid", OrderPaid).WithValidation<OrderPaidEvent>();
        events.MapPost("/order-cancelled", OrderCancelled).WithValidation<OrderCancelledEvent>();
        return app;
    }

    public static IEndpointRouteBuilder MapReportEndpoints(this IEndpointRouteBuilder app)
    {
        var reports = app.MapGroup("/api/reports").WithTags("Reports").RequireAuthorization(Policies.Admin);
        reports.MapGet("/daily-sales", DailySalesReport);
        reports.MapGet("/top-products", TopProducts);
        reports.MapGet("/summary", Summary);
        return app;
    }

    private static async Task<NoContent> OrderPaid(OrderPaidEvent e, ReportingDbContext db, TimeProvider clock, CancellationToken ct)
    {
        if (await db.SalesOrders.AnyAsync(o => o.OrderId == e.OrderId, ct))
        {
            return TypedResults.NoContent(); // already recorded
        }

        var orderedAt = DateTime.SpecifyKind(e.OrderedAtUtc, DateTimeKind.Utc);
        var order = new SalesOrder
        {
            OrderId = e.OrderId,
            OrderNumber = e.OrderNumber,
            CustomerId = e.CustomerId,
            OrderedAtUtc = orderedAt,
            OrderDate = DateOnly.FromDateTime(orderedAt),
            Total = e.Total,
            Currency = e.Currency.ToUpperInvariant(),
            ItemCount = e.Lines.Sum(l => l.Quantity),
            RecordedAtUtc = clock.GetUtcNow().UtcDateTime,
        };
        order.Lines.AddRange(e.Lines.Select(l => new SalesOrderLine
        {
            ProductId = l.ProductId,
            ProductName = l.ProductName,
            Quantity = l.Quantity,
            LineTotal = l.LineTotal,
        }));

        db.SalesOrders.Add(order);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // A concurrent retry may have recorded it first (primary key = OrderId): that is still a success
            db.ChangeTracker.Clear();
            if (!await db.SalesOrders.AsNoTracking().AnyAsync(o => o.OrderId == e.OrderId, ct))
            {
                throw;
            }
        }

        return TypedResults.NoContent();
    }

    private static async Task<NoContent> OrderCancelled(OrderCancelledEvent e, ReportingDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var order = await db.SalesOrders.SingleOrDefaultAsync(o => o.OrderId == e.OrderId, ct);
        if (order is { IsCancelled: false })
        {
            order.IsCancelled = true;
            order.CancelledAtUtc = clock.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(ct);
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<List<DailySales>>, ValidationProblem>> DailySalesReport(
        ReportingDbContext db, TimeProvider clock, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        if (!TryResolveRange(clock, from, to, out var start, out var end, out var problem))
        {
            return problem;
        }

        var rows = await db.SalesOrders.AsNoTracking()
            .Where(o => !o.IsCancelled && o.OrderDate >= start && o.OrderDate <= end)
            .GroupBy(o => o.OrderDate)
            .Select(g => new DailySales(g.Key, g.Count(), g.Sum(o => o.ItemCount), g.Sum(o => o.Total)))
            .ToListAsync(ct);

        return TypedResults.Ok(rows.OrderBy(r => r.Date).ToList());
    }

    private static async Task<Results<Ok<List<TopProduct>>, ValidationProblem>> TopProducts(
        ReportingDbContext db, TimeProvider clock, DateOnly? from, DateOnly? to, int? top, CancellationToken ct)
    {
        if (!TryResolveRange(clock, from, to, out var start, out var end, out var problem))
        {
            return problem;
        }

        var take = Math.Clamp(top ?? 10, 1, 100);

        // Aggregate and sort in SQL on an anonymous shape (translatable), then map to the response record
        var rows = await db.SalesOrderLines.AsNoTracking()
            .Where(l => !l.Order!.IsCancelled && l.Order.OrderDate >= start && l.Order.OrderDate <= end)
            .GroupBy(l => l.ProductId)
            .Select(g => new
            {
                ProductId = g.Key,
                ProductName = g.Max(l => l.ProductName),
                Quantity = g.Sum(l => l.Quantity),
                Revenue = g.Sum(l => l.LineTotal),
            })
            .OrderByDescending(p => p.Revenue)
            .Take(take)
            .ToListAsync(ct);

        return TypedResults.Ok(rows.Select(r => new TopProduct(r.ProductId, r.ProductName ?? string.Empty, r.Quantity, r.Revenue)).ToList());
    }

    private static async Task<Results<Ok<SalesSummary>, ValidationProblem>> Summary(
        ReportingDbContext db, TimeProvider clock, DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        if (!TryResolveRange(clock, from, to, out var start, out var end, out var problem))
        {
            return problem;
        }

        var inRange = db.SalesOrders.AsNoTracking().Where(o => o.OrderDate >= start && o.OrderDate <= end);
        var orders = await inRange.CountAsync(o => !o.IsCancelled, ct);
        var cancelled = await inRange.CountAsync(o => o.IsCancelled, ct);
        var revenue = await inRange.Where(o => !o.IsCancelled).SumAsync(o => (decimal?)o.Total, ct) ?? 0m;
        var average = orders == 0 ? 0m : Math.Round(revenue / orders, 2);

        return TypedResults.Ok(new SalesSummary(start, end, orders, cancelled, revenue, average));
    }

    /// <summary>Defaults to the last 30 days; ranges are inclusive and capped at a year.</summary>
    private static bool TryResolveRange(TimeProvider clock, DateOnly? from, DateOnly? to, out DateOnly start, out DateOnly end, out ValidationProblem problem)
    {
        end = to ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        start = from ?? end.AddDays(-(DefaultRangeDays - 1));
        problem = null!;

        string? error = start > end ? "'from' must be on or before 'to'."
            : end.DayNumber - start.DayNumber >= MaxRangeDays ? $"The range cannot exceed {MaxRangeDays} days."
            : null;
        if (error is null)
        {
            return true;
        }

        problem = TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["range"] = [error] });
        return false;
    }
}
