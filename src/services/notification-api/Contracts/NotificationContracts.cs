using System.ComponentModel.DataAnnotations;
using Orbitcart.Notification.Api.Domain;

namespace Orbitcart.Notification.Api.Contracts;

public sealed record SendNotificationRequest : IValidatableObject
{
    public NotificationChannel Channel { get; init; } = NotificationChannel.Email;

    [Required, MaxLength(256)]
    public string Recipient { get; init; } = string.Empty;

    [Required, MaxLength(200)]
    public string Subject { get; init; } = string.Empty;

    [Required, MaxLength(4000)]
    public string Body { get; init; } = string.Empty;

    public Guid? CorrelationId { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var valid = Channel switch
        {
            NotificationChannel.Email => new EmailAddressAttribute().IsValid(Recipient),
            NotificationChannel.Sms => System.Text.RegularExpressions.Regex.IsMatch(Recipient, @"^\+[1-9][0-9]{7,14}$"),
            _ => false,
        };

        if (!valid)
        {
            yield return new ValidationResult(
                Channel == NotificationChannel.Sms ? "SMS recipient must be an E.164 phone number (e.g. +61400123456)." : "Recipient must be an email address.",
                [nameof(Recipient)]);
        }
    }
}

public sealed record NotificationAccepted(Guid Id, NotificationStatus Status);

public sealed record NotificationResponse(
    Guid Id, NotificationChannel Channel, string Recipient, string Subject, NotificationStatus Status,
    int Attempts, string? LastError, Guid? CorrelationId, DateTime CreatedAtUtc, DateTime? SentAtUtc)
{
    public static NotificationResponse From(Domain.Notification n) =>
        new(n.Id, n.Channel, n.Recipient, n.Subject, n.Status, n.Attempts, n.LastError, n.CorrelationId, n.CreatedAtUtc, n.SentAtUtc);
}
