using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Reporting.Api.Domain;

namespace Orbitcart.Reporting.Api.Data;

public sealed class ReportingDbContext(DbContextOptions<ReportingDbContext> options) : DbContext(options)
{
    public DbSet<SalesOrder> SalesOrders => Set<SalesOrder>();
    public DbSet<SalesOrderLine> SalesOrderLines => Set<SalesOrderLine>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.ApplyOrbitcartConventions();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SalesOrder>(e =>
        {
            e.ToTable("SalesOrders");
            e.HasKey(x => x.OrderId);
            e.Property(x => x.OrderId).ValueGeneratedNever();
            e.Property(x => x.OrderNumber).HasMaxLength(30).IsUnicode(false).IsRequired();
            e.Property(x => x.Currency).HasMaxLength(3).IsFixedLength().IsUnicode(false).IsRequired();
            e.HasIndex(x => new { x.OrderDate, x.IsCancelled });
            e.HasIndex(x => x.CustomerId);
            e.HasMany(x => x.Lines)
                .WithOne(l => l.Order)
                .HasForeignKey(l => l.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SalesOrderLine>(e =>
        {
            e.ToTable("SalesOrderLines");
            e.HasKey(x => x.Id);
            e.Property(x => x.ProductName).HasMaxLength(200).IsRequired();
            e.HasIndex(x => x.ProductId);
        });
    }
}

public sealed class DesignTimeFactory : SqlServerDesignTimeFactory<ReportingDbContext>;
