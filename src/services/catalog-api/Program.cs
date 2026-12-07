using Orbitcart.BuildingBlocks;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Catalog.Api.Data;
using Orbitcart.Catalog.Api.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("catalog-api");
builder.AddServiceDatabase<CatalogDbContext>();

var app = builder.Build();

if (await app.MigrateDatabaseAsync<CatalogDbContext>())
{
    return;
}

app.UseServiceDefaults();
app.MapCategoryEndpoints();
app.MapProductEndpoints();

app.Run();

public partial class Program;
