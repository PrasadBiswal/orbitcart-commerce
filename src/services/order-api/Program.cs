using Orbitcart.BuildingBlocks;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Order.Api.Application;
using Orbitcart.Order.Api.Clients;
using Orbitcart.Order.Api.Data;
using Orbitcart.Order.Api.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("order-api");
builder.AddServiceDatabase<OrderDbContext>();

// Downstream services (base URLs from Services:<Name>)
builder.Services.AddServiceClient<ICartClient, CartClient>("Cart");
builder.Services.AddServiceClient<IInventoryClient, InventoryClient>("Inventory");
builder.Services.AddServiceClient<IPaymentClient, PaymentClient>("Payment");
builder.Services.AddServiceClient<IShippingClient, ShippingClient>("Shipping");
builder.Services.AddServiceClient<INotificationClient, NotificationClient>("Notification");
builder.Services.AddServiceClient<IReportingClient, ReportingClient>("Reporting");

builder.Services.AddSingleton<OrderMetrics>();
builder.Services.AddScoped<OrderWorkflow>();

var app = builder.Build();

if (await app.MigrateDatabaseAsync<OrderDbContext>())
{
    return;
}

app.UseServiceDefaults();
app.MapOrderEndpoints();

app.Run();

public partial class Program;
