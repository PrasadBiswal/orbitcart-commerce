using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Orbitcart.BuildingBlocks.Data;

/// <summary>
/// Lets `dotnet ef migrations add` build the DbContext without starting the web host.
/// Each service declares: <c>public sealed class DesignTimeFactory : SqlServerDesignTimeFactory&lt;MyDbContext&gt;;</c>
/// The connection string is only used by commands that talk to a database (e.g. `dotnet ef database update`).
/// </summary>
public abstract class SqlServerDesignTimeFactory<TContext> : IDesignTimeDbContextFactory<TContext>
    where TContext : DbContext
{
    public TContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ORBITCART_DESIGN_CONNECTION")
            ?? "Server=localhost,1433;Database=OrbitcartDesign;Integrated Security=false;TrustServerCertificate=True";

        var options = new DbContextOptionsBuilder<TContext>().UseSqlServer(connectionString).Options;
        return (TContext)Activator.CreateInstance(typeof(TContext), options)!;
    }
}
