using Orbitcart.BuildingBlocks;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Reporting.Api.Data;
using Orbitcart.Reporting.Api.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("reporting-api");
builder.AddServiceDatabase<ReportingDbContext>();

var app = builder.Build();

if (await app.MigrateDatabaseAsync<ReportingDbContext>())
{
    return;
}

app.UseServiceDefaults();
app.MapEventEndpoints();
app.MapReportEndpoints();

app.Run();

public partial class Program;
