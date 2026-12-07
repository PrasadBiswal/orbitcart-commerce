using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Pricing.Api.Domain;

namespace Orbitcart.Pricing.Api.Data;

public sealed class PricingDbContext(DbContextOptions<PricingDbContext> options) : DbContext(options)
{
    public DbSet<Price> Prices => Set<Price>();
    public DbSet<Discount> Discounts => Set<Discount>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.ApplyOrbitcartConventions();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Price>(e =>
        {
            e.ToTable("Prices", t => t.HasCheckConstraint("CK_Prices_Amount", "[Amount] > 0"));
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.ProductId).IsUnique();
            e.Property(x => x.Currency).HasMaxLength(3).IsFixedLength().IsUnicode(false).IsRequired();
        });

        modelBuilder.Entity<Discount>(e =>
        {
            e.ToTable("Discounts", t =>
            {
                t.HasCheckConstraint("CK_Discounts_Percentage", "[Percentage] > 0 AND [Percentage] <= 90");
                t.HasCheckConstraint("CK_Discounts_Window", "[EndsAtUtc] > [StartsAtUtc]");
            });
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Percentage).HasPrecision(5, 2);
            e.HasIndex(x => new { x.ProductId, x.IsActive, x.StartsAtUtc, x.EndsAtUtc });
        });
    }
}

public sealed class DesignTimeFactory : SqlServerDesignTimeFactory<PricingDbContext>;
