using Orbitcart.BuildingBlocks;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Customer.Api.Data;
using Orbitcart.Customer.Api.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("customer-api");
builder.AddServiceDatabase<CustomerDbContext>();

var app = builder.Build();

if (await app.MigrateDatabaseAsync<CustomerDbContext>())
{
    return;
}

app.UseServiceDefaults();
app.MapCustomerEndpoints();

app.Run();

public partial class Program;
