using Microsoft.EntityFrameworkCore;
using Orbitcart.BuildingBlocks.Data;
using Orbitcart.Payment.Api.Domain;

namespace Orbitcart.Payment.Api.Data;

public sealed class PaymentDbContext(DbContextOptions<PaymentDbContext> options) : DbContext(options)
{
    public DbSet<Domain.Payment> Payments => Set<Domain.Payment>();
    public DbSet<Refund> Refunds => Set<Refund>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.ApplyOrbitcartConventions();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Domain.Payment>(e =>
        {
            e.ToTable("Payments", t =>
            {
                t.HasCheckConstraint("CK_Payments_Amount", "[Amount] > 0");
                t.HasCheckConstraint("CK_Payments_Refunded", "[RefundedAmount] >= 0 AND [RefundedAmount] <= [Amount]");
            });
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.OrderId).IsUnique();
            e.HasIndex(x => x.CustomerId);
            e.Property(x => x.Currency).HasMaxLength(3).IsFixedLength().IsUnicode(false).IsRequired();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
            e.Property(x => x.ProviderReference).HasMaxLength(100).IsUnicode(false);
            e.Property(x => x.FailureReason).HasMaxLength(200);
            e.Ignore(x => x.RefundableAmount);
            e.HasMany(x => x.Refunds)
                .WithOne()
                .HasForeignKey(r => r.PaymentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Refund>(e =>
        {
            e.ToTable("Refunds", t => t.HasCheckConstraint("CK_Refunds_Amount", "[Amount] > 0"));
            e.HasKey(x => x.Id);
            e.Property(x => x.Reason).HasMaxLength(200).IsRequired();
            e.HasIndex(x => x.PaymentId);
        });
    }
}

public sealed class DesignTimeFactory : SqlServerDesignTimeFactory<PaymentDbContext>;
