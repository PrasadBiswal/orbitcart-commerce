using Orbitcart.BuildingBlocks;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Notification.Api.Data;
using Orbitcart.Notification.Api.Delivery;
using Orbitcart.Notification.Api.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("notification-api");
builder.AddServiceDatabase<NotificationDbContext>();
builder.Services.Configure<DispatchOptions>(builder.Configuration.GetSection("Notifications"));
builder.Services.AddSingleton<INotificationSender, LoggingNotificationSender>();
builder.Services.AddScoped<NotificationDispatcher>();
builder.Services.AddHostedService<NotificationDispatchWorker>();

var app = builder.Build();

if (await app.MigrateDatabaseAsync<NotificationDbContext>())
{
    return;
}

app.UseServiceDefaults();
app.MapNotificationEndpoints();

app.Run();

public partial class Program;
