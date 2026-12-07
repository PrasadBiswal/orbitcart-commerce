using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Shipping.Api.Domain;

namespace Orbitcart.Shipping.Api.Data;

public sealed class ShippingDbContext(DbContextOptions<ShippingDbContext> options) : DbContext(options)
{
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<TrackingEvent> TrackingEvents => Set<TrackingEvent>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.ApplyOrbitcartConventions();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Shipment>(e =>
        {
            e.ToTable("Shipments");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.OrderId).IsUnique();
            e.HasIndex(x => x.CustomerId);
            e.Property(x => x.Carrier).HasMaxLength(50).IsRequired();
            e.Property(x => x.TrackingNumber).HasMaxLength(30).IsUnicode(false).IsRequired();
            e.HasIndex(x => x.TrackingNumber).IsUnique();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
            e.OwnsOne(x => x.Address, a =>
            {
                a.Property(p => p.RecipientName).HasColumnName("ShipToName").HasMaxLength(200).IsRequired();
                a.Property(p => p.Line1).HasColumnName("ShipToLine1").HasMaxLength(200).IsRequired();
                a.Property(p => p.Line2).HasColumnName("ShipToLine2").HasMaxLength(200);
                a.Property(p => p.City).HasColumnName("ShipToCity").HasMaxLength(100).IsRequired();
                a.Property(p => p.State).HasColumnName("ShipToState").HasMaxLength(100).IsRequired();
                a.Property(p => p.PostalCode).HasColumnName("ShipToPostalCode").HasMaxLength(20).IsRequired();
                a.Property(p => p.Country).HasColumnName("ShipToCountry").HasMaxLength(2).IsFixedLength().IsRequired();
            });
            e.Navigation(x => x.Address).IsRequired();
            e.HasMany(x => x.Events)
                .WithOne()
                .HasForeignKey(t => t.ShipmentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TrackingEvent>(e =>
        {
            e.ToTable("TrackingEvents");
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
            e.Property(x => x.Location).HasMaxLength(100);
            e.Property(x => x.Note).HasMaxLength(500);
            e.HasIndex(x => new { x.ShipmentId, x.OccurredAtUtc });
        });
    }
}

public sealed class DesignTimeFactory : SqlServerDesignTimeFactory<ShippingDbContext>;
