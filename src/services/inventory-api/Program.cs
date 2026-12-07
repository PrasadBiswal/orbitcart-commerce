using Orbitcart.BuildingBlocks;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Inventory.Api.Data;
using Orbitcart.Inventory.Api.Endpoints;
using Orbitcart.Inventory.Api.Workers;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("inventory-api");
builder.AddServiceDatabase<InventoryDbContext>();
builder.Services.Configure<ReservationExpiryOptions>(builder.Configuration.GetSection("Inventory"));
builder.Services.AddHostedService<ReservationExpiryWorker>();

var app = builder.Build();

if (await app.MigrateDatabaseAsync<InventoryDbContext>())
{
    return;
}

app.UseServiceDefaults();
app.MapStockEndpoints();
app.MapReservationEndpoints();

app.Run();

public partial class Program;
