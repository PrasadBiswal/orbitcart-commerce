using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Inventory.Api.Domain;

namespace Orbitcart.Inventory.Api.Data;

public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DbContext(options)
{
    public DbSet<StockItem> StockItems => Set<StockItem>();
    public DbSet<Reservation> Reservations => Set<Reservation>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.ApplyOrbitcartConventions();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StockItem>(e =>
        {
            e.ToTable("StockItems", t =>
            {
                t.HasCheckConstraint("CK_StockItems_OnHand", "[OnHand] >= 0");
                t.HasCheckConstraint("CK_StockItems_Reserved", "[Reserved] >= 0 AND [Reserved] <= [OnHand]");
            });
            e.HasKey(x => x.ProductId);
            e.Property(x => x.ProductId).ValueGeneratedNever();
            e.Property(x => x.RowVersion).IsRowVersion();
            e.Ignore(x => x.Available);
        });

        modelBuilder.Entity<Reservation>(e =>
        {
            e.ToTable("Reservations");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.OrderId).IsUnique();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
            e.HasIndex(x => new { x.Status, x.ExpiresAtUtc });
            e.HasMany(x => x.Lines)
                .WithOne()
                .HasForeignKey(l => l.ReservationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ReservationLine>(e =>
        {
            e.ToTable("ReservationLines", t => t.HasCheckConstraint("CK_ReservationLines_Quantity", "[Quantity] > 0"));
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ReservationId, x.ProductId }).IsUnique();
        });
    }
}

public sealed class DesignTimeFactory : SqlServerDesignTimeFactory<InventoryDbContext>;
