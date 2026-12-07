using Orbitcart.BuildingBlocks;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Shipping.Api.Data;
using Orbitcart.Shipping.Api.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("shipping-api");
builder.AddServiceDatabase<ShippingDbContext>();

var app = builder.Build();

if (await app.MigrateDatabaseAsync<ShippingDbContext>())
{
    return;
}

app.UseServiceDefaults();
app.MapShipmentEndpoints();

app.Run();

public partial class Program;
