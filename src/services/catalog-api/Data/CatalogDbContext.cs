using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Catalog.Api.Domain;

namespace Orbitcart.Catalog.Api.Data;

public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options) : DbContext(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.ApplyOrbitcartConventions();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Category>(e =>
        {
            e.ToTable("Categories");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Slug).HasMaxLength(120).IsUnicode(false).IsRequired();
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Description).HasMaxLength(500);
        });

        modelBuilder.Entity<Product>(e =>
        {
            e.ToTable("Products");
            e.HasKey(x => x.Id);
            e.Property(x => x.Sku).HasMaxLength(64).IsUnicode(false).IsRequired();
            e.HasIndex(x => x.Sku).IsUnique();
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.HasIndex(x => x.Name);
            e.Property(x => x.Description).HasMaxLength(4000);
            e.Property(x => x.Brand).HasMaxLength(100);
            e.Property(x => x.ImageUrl).HasMaxLength(500);
            e.HasIndex(x => new { x.CategoryId, x.IsActive });
            e.HasOne(x => x.Category)
                .WithMany(c => c.Products)
                .HasForeignKey(x => x.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}

public sealed class DesignTimeFactory : SqlServerDesignTimeFactory<CatalogDbContext>;
