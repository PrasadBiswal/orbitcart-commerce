namespace Orbitcart.Notification.Api.Domain;

public enum NotificationChannel
{
    Email,
    Sms,
}

public enum NotificationStatus
{
    Queued,
    Sent,
    Failed,
}

/// <summary>An outbound message. Stored first (Queued), then sent by the background dispatcher (outbox pattern).</summary>
public sealed class Notification
{
    public Guid Id { get; set; }
    public NotificationChannel Channel { get; set; }
    public string Recipient { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;

    /// <summary>Business id the message is about (e.g. order id), for support look-ups.</summary>
    public Guid? CorrelationId { get; set; }

    public NotificationStatus Status { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? SentAtUtc { get; set; }

    public void MarkSent(DateTime now)
    {
        Attempts++;
        Status = NotificationStatus.Sent;
        SentAtUtc = now;
        LastError = null;
    }

    public void MarkAttemptFailed(string error, int maxAttempts)
    {
        Attempts++;
        LastError = error.Length > 500 ? error[..500] : error;
        if (Attempts >= maxAttempts)
        {
            Status = NotificationStatus.Failed;
        }
    }
}
