using Orbitcart.BuildingBlocks;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Pricing.Api.Data;
using Orbitcart.Pricing.Api.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("pricing-api");
builder.AddServiceDatabase<PricingDbContext>();

var app = builder.Build();

if (await app.MigrateDatabaseAsync<PricingDbContext>())
{
    return;
}

app.UseServiceDefaults();
app.MapPriceEndpoints();
app.MapDiscountEndpoints();

app.Run();

public partial class Program;
