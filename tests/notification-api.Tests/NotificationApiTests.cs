using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Orbitcart.Notification.Api.Contracts;
using Orbitcart.Notification.Api.Delivery;
using Orbitcart.Notification.Api.Domain;

namespace Orbitcart.Notification.Api.Tests;

/// <summary>Sender that fails for recipients starting with "fail".</summary>
public sealed class FlakySender : INotificationSender
{
    public List<Guid> Sent { get; } = [];

    public Task SendAsync(Domain.Notification notification, CancellationToken ct)
    {
        if (notification.Recipient.StartsWith("fail", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("SMTP relay unavailable");
        }

        lock (Sent)
        {
            Sent.Add(notification.Id);
        }

        return Task.CompletedTask;
    }
}

public sealed class NotificationApiFactory : ServiceApiFactory<Program>
{
    public FlakySender Sender { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Notifications:DispatchIntervalSeconds", "3600"); // tests drive the dispatcher directly
    }

    protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<INotificationSender>(Sender);

    public async Task DispatchAsync()
    {
        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<NotificationDispatcher>().DispatchPendingAsync(CancellationToken.None);
    }
}

public sealed class NotificationApiTests(NotificationApiFactory factory) : IClassFixture<NotificationApiFactory>
{
    private readonly HttpClient _caller = factory.CreateClientAs(Guid.NewGuid());
    private readonly HttpClient _admin = factory.CreateAdminClient();

    private async Task<NotificationAccepted> EnqueueAsync(string recipient, string channel = "Email")
    {
        var response = await _caller.PostJsonAsync("/api/notifications", new
        {
            channel,
            recipient,
            subject = "Your order is confirmed",
            body = "Thanks for shopping with Orbitcart.",
            correlationId = Guid.NewGuid(),
        });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return await response.ReadAsAsync<NotificationAccepted>();
    }

    private async Task<NotificationResponse> GetAsync(Guid id) =>
        await (await _admin.GetAsync($"/api/notifications/{id}")).ReadAsAsync<NotificationResponse>();

    [Theory]
    [InlineData("jane.doe@example.com", "j***@example.com")]
    [InlineData("+61400123456", "***3456")]
    public void Recipients_are_masked_in_logs(string recipient, string expected) =>
        Assert.Equal(expected, LoggingNotificationSender.Mask(recipient));

    [Fact]
    public async Task Notification_is_queued_then_sent_by_the_dispatcher()
    {
        var accepted = await EnqueueAsync("jane@example.com");
        Assert.Equal(NotificationStatus.Queued, accepted.Status);

        await factory.DispatchAsync();

        var sent = await GetAsync(accepted.Id);
        Assert.Equal(NotificationStatus.Sent, sent.Status);
        Assert.NotNull(sent.SentAtUtc);
        Assert.Contains(accepted.Id, factory.Sender.Sent);
    }

    [Fact]
    public async Task Failing_sends_are_retried_then_marked_failed()
    {
        var accepted = await EnqueueAsync("fail@example.com");

        await factory.DispatchAsync();
        var afterOne = await GetAsync(accepted.Id);
        Assert.Equal((NotificationStatus.Queued, 1), (afterOne.Status, afterOne.Attempts));

        await factory.DispatchAsync();
        await factory.DispatchAsync();
        var failed = await GetAsync(accepted.Id);
        Assert.Equal((NotificationStatus.Failed, 3), (failed.Status, failed.Attempts));
        Assert.Contains("SMTP", failed.LastError);
    }

    [Theory]
    [InlineData("Email", "not-an-email")]
    [InlineData("Sms", "0400123456")]
    public async Task Recipient_must_match_channel(string channel, string recipient)
    {
        var response = await _caller.PostJsonAsync("/api/notifications", new { channel, recipient, subject = "s", body = "b" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Reading_notifications_requires_admin()
    {
        var accepted = await EnqueueAsync("x@example.com");
        Assert.Equal(HttpStatusCode.Forbidden, (await _caller.GetAsync($"/api/notifications/{accepted.Id}")).StatusCode);
    }
}
