using Microsoft.EntityFrameworkCore;
using PayFlow.Domain.Entities;

namespace PayFlow.Infrastructure.Persistence;

public sealed class PayFlowDbContext(DbContextOptions<PayFlowDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<BankTransaction> BankTransactions => Set<BankTransaction>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Order>(entity =>
        {
            entity.ToTable("Orders");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.Code)
                .IsRequired()
                .HasMaxLength(50);

            entity.Property(x => x.Amount)
                .HasPrecision(18, 2);

            entity.Property(x => x.PaidAmount)
                .HasPrecision(18, 2);

            entity.HasIndex(x => new { x.TenantId, x.Code })
                .IsUnique();

            entity.Property(x => x.RowVersion)
                .IsRowVersion();
        });

        modelBuilder.Entity<BankTransaction>(entity =>
        {
            entity.ToTable("BankTransactions");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.GatewayTransactionId)
                .IsRequired()
                .HasMaxLength(100);

            entity.Property(x => x.ReferenceCode)
                .HasMaxLength(100);

            entity.Property(x => x.Content)
                .IsRequired()
                .HasMaxLength(500);

            entity.Property(x => x.Amount)
                .HasPrecision(18, 2);

            // Ultimate idempotency guard enforced by SQL Server.
            entity.HasIndex(x => x.GatewayTransactionId)
                .IsUnique();

            entity.HasIndex(x => new { x.TenantId, x.TransactionDate });
        });
    }
}
