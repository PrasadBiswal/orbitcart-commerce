using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Data;

namespace Orbitcart.Review.Api.Data;

public sealed class ReviewDbContext(DbContextOptions<ReviewDbContext> options) : DbContext(options)
{
    public DbSet<Domain.Review> Reviews => Set<Domain.Review>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.ApplyOrbitcartConventions();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Domain.Review>(e =>
        {
            e.ToTable("Reviews", t => t.HasCheckConstraint("CK_Reviews_Rating", "[Rating] BETWEEN 1 AND 5"));
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ProductId, x.CustomerId }).IsUnique();
            e.HasIndex(x => new { x.ProductId, x.Status, x.CreatedAtUtc });
            e.Property(x => x.AuthorName).HasMaxLength(100).IsRequired();
            e.Property(x => x.Rating).HasConversion<byte>(); // stored as tinyint (1-5)
            e.Property(x => x.Title).HasMaxLength(120).IsRequired();
            e.Property(x => x.Comment).HasMaxLength(2000);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10).IsUnicode(false);
        });
    }
}

public sealed class DesignTimeFactory : SqlServerDesignTimeFactory<ReviewDbContext>;
