using Orbitcart.BuildingBlocks;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Cart.Api.Clients;
using Orbitcart.Cart.Api.Data;
using Orbitcart.Cart.Api.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("cart-api");
builder.AddServiceDatabase<CartDbContext>();
builder.Services.AddServiceClient<ICatalogClient, CatalogClient>("Catalog");
builder.Services.AddServiceClient<IPricingClient, PricingClient>("Pricing");

var app = builder.Build();

if (await app.MigrateDatabaseAsync<CartDbContext>())
{
    return;
}

app.UseServiceDefaults();
app.MapCartEndpoints();

app.Run();

public partial class Program;
