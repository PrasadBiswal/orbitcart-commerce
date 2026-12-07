using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Orbitcart.Notification.Api.Data;
using Orbitcart.Notification.Api.Domain;

namespace Orbitcart.Notification.Api.Delivery;

public sealed class DispatchOptions
{
    public int DispatchIntervalSeconds { get; set; } = 5;
    public int BatchSize { get; set; } = 20;
    public int MaxAttempts { get; set; } = 3;
}

/// <summary>Delivery channel (SES, SNS, Twilio...). Swap the implementation without touching the API.</summary>
public interface INotificationSender
{
    Task SendAsync(Domain.Notification notification, CancellationToken ct);
}

/// <summary>Simulated sender: logs the message with the recipient masked (no PII in logs).</summary>
public sealed class LoggingNotificationSender(ILogger<LoggingNotificationSender> logger) : INotificationSender
{
    public Task SendAsync(Domain.Notification notification, CancellationToken ct)
    {
        logger.LogInformation("Simulated {Channel} to {Recipient}: {Subject} (notification {NotificationId})",
            notification.Channel, Mask(notification.Recipient), notification.Subject, notification.Id);
        return Task.CompletedTask;
    }

    /// <summary>jane.doe@example.com → j***@example.com, +61400123456 → ***3456</summary>
    public static string Mask(string recipient)
    {
        var at = recipient.IndexOf('@');
        if (at > 0)
        {
            return $"{recipient[0]}***{recipient[at..]}";
        }

        return recipient.Length > 4 ? $"***{recipient[^4..]}" : "***";
    }
}

/// <summary>Sends one batch of queued notifications. Failed sends are retried until MaxAttempts.</summary>
public sealed class NotificationDispatcher(
    NotificationDbContext db, INotificationSender sender, IOptions<DispatchOptions> options, TimeProvider clock,
    ILogger<NotificationDispatcher> logger)
{
    public async Task<int> DispatchPendingAsync(CancellationToken ct)
    {
        var settings = options.Value;
        var batch = await db.Notifications
            .Where(n => n.Status == NotificationStatus.Queued)
            .OrderBy(n => n.CreatedAtUtc)
            .Take(settings.BatchSize)
            .ToListAsync(ct);

        foreach (var notification in batch)
        {
            try
            {
                await sender.SendAsync(notification, ct);
                notification.MarkSent(clock.GetUtcNow().UtcDateTime);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Sending notification {NotificationId} failed (attempt {Attempt})", notification.Id, notification.Attempts + 1);
                notification.MarkAttemptFailed(ex.Message, settings.MaxAttempts);
            }
        }

        if (batch.Count > 0)
        {
            await db.SaveChangesAsync(ct);
        }

        return batch.Count;
    }
}

public sealed class NotificationDispatchWorker(IServiceScopeFactory scopes, IOptions<DispatchOptions> options, TimeProvider clock, ILogger<NotificationDispatchWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, options.Value.DispatchIntervalSeconds)), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<NotificationDispatcher>().DispatchPendingAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Notification dispatch cycle failed");
            }
        }
    }
}
