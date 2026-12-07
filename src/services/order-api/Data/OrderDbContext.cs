using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Order.Api.Domain;

namespace Orbitcart.Order.Api.Data;

public sealed class OrderDbContext(DbContextOptions<OrderDbContext> options) : DbContext(options)
{
    public DbSet<Domain.Order> Orders => Set<Domain.Order>();
    public DbSet<OrderLine> OrderLines => Set<OrderLine>();
    public DbSet<OrderStatusChange> OrderStatusHistory => Set<OrderStatusChange>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.ApplyOrbitcartConventions();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Domain.Order>(e =>
        {
            e.ToTable("Orders", t =>
            {
                t.HasCheckConstraint("CK_Orders_Total", "[Total] = [Subtotal] + [ShippingFee]");
                t.HasCheckConstraint("CK_Orders_Amounts", "[Subtotal] >= 0 AND [ShippingFee] >= 0");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever(); // GUID v7 assigned before stock is reserved
            e.Property(x => x.OrderNumber).HasMaxLength(20).IsUnicode(false).IsRequired();
            e.HasIndex(x => x.OrderNumber).IsUnique();
            e.HasIndex(x => new { x.CustomerId, x.CreatedAtUtc });
            e.HasIndex(x => x.Status);
            e.Property(x => x.CustomerEmail).HasMaxLength(256);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
            e.Property(x => x.Currency).HasMaxLength(3).IsFixedLength().IsUnicode(false).IsRequired();
            e.Property(x => x.FailureReason).HasMaxLength(200);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.OwnsOne(x => x.ShippingAddress, a =>
            {
                a.Property(p => p.RecipientName).HasColumnName("ShipToName").HasMaxLength(200).IsRequired();
                a.Property(p => p.Line1).HasColumnName("ShipToLine1").HasMaxLength(200).IsRequired();
                a.Property(p => p.Line2).HasColumnName("ShipToLine2").HasMaxLength(200);
                a.Property(p => p.City).HasColumnName("ShipToCity").HasMaxLength(100).IsRequired();
                a.Property(p => p.State).HasColumnName("ShipToState").HasMaxLength(100).IsRequired();
                a.Property(p => p.PostalCode).HasColumnName("ShipToPostalCode").HasMaxLength(20).IsRequired();
                a.Property(p => p.Country).HasColumnName("ShipToCountry").HasMaxLength(2).IsFixedLength().IsRequired();
            });
            e.Navigation(x => x.ShippingAddress).IsRequired();
            e.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.History).WithOne().HasForeignKey(h => h.OrderId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderLine>(e =>
        {
            e.ToTable("OrderLines", t => t.HasCheckConstraint("CK_OrderLines_Quantity", "[Quantity] > 0"));
            e.HasKey(x => x.Id);
            e.Property(x => x.ProductName).HasMaxLength(200).IsRequired();
            e.HasIndex(x => x.OrderId);
            e.HasIndex(x => x.ProductId);
        });

        modelBuilder.Entity<OrderStatusChange>(e =>
        {
            e.ToTable("OrderStatusHistory");
            e.HasKey(x => x.Id);
            e.Property(x => x.FromStatus).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
            e.Property(x => x.ToStatus).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
            e.Property(x => x.Reason).HasMaxLength(200);
            e.HasIndex(x => new { x.OrderId, x.ChangedAtUtc });
        });
    }
}

public sealed class DesignTimeFactory : SqlServerDesignTimeFactory<OrderDbContext>;
