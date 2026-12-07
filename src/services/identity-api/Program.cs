using Microsoft.AspNetCore.Identity;
using Orbitcart.BuildingBlocks;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Identity.Api.Data;
using Orbitcart.Identity.Api.Domain;
using Orbitcart.Identity.Api.Endpoints;
using Orbitcart.Identity.Api.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("identity-api");
builder.AddServiceDatabase<IdentityDbContext>();
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddSingleton<TokenService>();

var app = builder.Build();

if (await app.MigrateDatabaseAsync<IdentityDbContext>())
{
    return;
}

await app.SeedAdminAsync();

app.UseServiceDefaults();
app.MapAuthEndpoints();
app.MapUserEndpoints();

app.Run();

public partial class Program;
