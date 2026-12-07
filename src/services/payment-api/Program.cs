using Orbitcart.BuildingBlocks;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Payment.Api.Data;
using Orbitcart.Payment.Api.Endpoints;
using Orbitcart.Payment.Api.Gateway;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("payment-api");
builder.AddServiceDatabase<PaymentDbContext>();
builder.Services.AddSingleton<IPaymentGateway, SimulatedPaymentGateway>();

var app = builder.Build();

if (await app.MigrateDatabaseAsync<PaymentDbContext>())
{
    return;
}

app.UseServiceDefaults();
app.MapPaymentEndpoints();

app.Run();

public partial class Program;
