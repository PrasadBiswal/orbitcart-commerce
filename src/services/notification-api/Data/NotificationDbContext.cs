using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Data;

namespace Orbitcart.Notification.Api.Data;

public sealed class NotificationDbContext(DbContextOptions<NotificationDbContext> options) : DbContext(options)
{
    public DbSet<Domain.Notification> Notifications => Set<Domain.Notification>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.ApplyOrbitcartConventions();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Domain.Notification>(e =>
        {
            e.ToTable("Notifications");
            e.HasKey(x => x.Id);
            e.Property(x => x.Channel).HasConversion<string>().HasMaxLength(10).IsUnicode(false);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10).IsUnicode(false);
            e.Property(x => x.Recipient).HasMaxLength(256).IsRequired();
            e.Property(x => x.Subject).HasMaxLength(200).IsRequired();
            e.Property(x => x.Body).HasMaxLength(4000).IsRequired();
            e.Property(x => x.LastError).HasMaxLength(500);
            e.HasIndex(x => new { x.Status, x.CreatedAtUtc }); // dispatcher query
            e.HasIndex(x => x.CorrelationId);
        });
    }
}

public sealed class DesignTimeFactory : SqlServerDesignTimeFactory<NotificationDbContext>;
