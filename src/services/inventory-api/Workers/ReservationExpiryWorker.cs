using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Orbitcart.Inventory.Api.Data;
using Orbitcart.Inventory.Api.Domain;

namespace Orbitcart.Inventory.Api.Workers;

public sealed class ReservationExpiryOptions
{
    public int ExpiryScanSeconds { get; set; } = 60;
    public int ExpiryBatchSize { get; set; } = 50;
}

/// <summary>Releases reservations whose order never completed (e.g. checkout crashed before payment).</summary>
public sealed class ReservationExpiryWorker(
    IServiceScopeFactory scopes, IOptions<ReservationExpiryOptions> options, TimeProvider clock, ILogger<ReservationExpiryWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(5, options.Value.ExpiryScanSeconds)), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                var released = await ReleaseExpiredAsync(stoppingToken);
                if (released > 0)
                {
                    logger.LogInformation("Released {Count} expired reservations", released);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Reservation expiry scan failed");
            }
        }
    }

    public async Task<int> ReleaseExpiredAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
        var now = clock.GetUtcNow().UtcDateTime;

        var expired = await db.Reservations.Include(r => r.Lines)
            .Where(r => r.Status == ReservationStatus.Active && r.ExpiresAtUtc <= now)
            .OrderBy(r => r.ExpiresAtUtc)
            .Take(options.Value.ExpiryBatchSize)
            .ToListAsync(ct);
        if (expired.Count == 0)
        {
            return 0;
        }

        var productIds = expired.SelectMany(r => r.Lines).Select(l => l.ProductId).Distinct().ToList();
        var stock = await db.StockItems.Where(s => productIds.Contains(s.ProductId)).ToDictionaryAsync(s => s.ProductId, ct);
        expired.ForEach(r => r.Release(stock, now));

        await db.SaveChangesAsync(ct);
        return expired.Count;
    }
}
