using Orbitcart.BuildingBlocks;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Review.Api.Data;
using Orbitcart.Review.Api.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("review-api");
builder.AddServiceDatabase<ReviewDbContext>();

var app = builder.Build();

if (await app.MigrateDatabaseAsync<ReviewDbContext>())
{
    return;
}

app.UseServiceDefaults();
app.MapReviewEndpoints();

app.Run();

public partial class Program;
