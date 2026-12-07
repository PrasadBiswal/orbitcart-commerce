using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Auth;
using Orbitcart.BuildingBlocks.Paging;
using Orbitcart.BuildingBlocks.Validation;
using Orbitcart.Notification.Api.Contracts;
using Orbitcart.Notification.Api.Data;
using Orbitcart.Notification.Api.Domain;

namespace Orbitcart.Notification.Api.Endpoints;

public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var notifications = app.MapGroup("/api/notifications").WithTags("Notifications");
        notifications.MapPost("/", Enqueue).WithValidation<SendNotificationRequest>().RequireAuthorization();
        notifications.MapGet("/{id:guid}", GetById).RequireAuthorization(Policies.Admin);
        notifications.MapGet("/", List).RequireAuthorization(Policies.Admin);
        return app;
    }

    /// <summary>Stores the message and returns immediately (202). The dispatcher sends it in the background.</summary>
    private static async Task<Accepted<NotificationAccepted>> Enqueue(
        SendNotificationRequest request, NotificationDbContext db, TimeProvider clock, CancellationToken ct)
    {
        var notification = new Domain.Notification
        {
            Channel = request.Channel,
            Recipient = request.Recipient.Trim(),
            Subject = request.Subject.Trim(),
            Body = request.Body,
            CorrelationId = request.CorrelationId,
            Status = NotificationStatus.Queued,
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime,
        };
        db.Notifications.Add(notification);
        await db.SaveChangesAsync(ct);
        return TypedResults.Accepted($"/api/notifications/{notification.Id}", new NotificationAccepted(notification.Id, notification.Status));
    }

    private static async Task<Results<Ok<NotificationResponse>, NotFound>> GetById(Guid id, NotificationDbContext db, CancellationToken ct)
    {
        var notification = await db.Notifications.AsNoTracking().SingleOrDefaultAsync(n => n.Id == id, ct);
        return notification is null ? TypedResults.NotFound() : TypedResults.Ok(NotificationResponse.From(notification));
    }

    private static async Task<Ok<PagedResult<NotificationResponse>>> List(
        NotificationDbContext db, NotificationStatus? status, Guid? correlationId, int? page, int? pageSize, CancellationToken ct)
    {
        var query = db.Notifications.AsNoTracking();
        if (status is { } s)
        {
            query = query.Where(n => n.Status == s);
        }

        if (correlationId is { } c)
        {
            query = query.Where(n => n.CorrelationId == c);
        }

        var result = await query
            .OrderByDescending(n => n.CreatedAtUtc)
            .Select(n => new NotificationResponse(n.Id, n.Channel, n.Recipient, n.Subject, n.Status, n.Attempts, n.LastError,
                n.CorrelationId, n.CreatedAtUtc, n.SentAtUtc))
            .ToPagedResultAsync(PageRequest.From(page, pageSize), ct);
        return TypedResults.Ok(result);
    }
}
