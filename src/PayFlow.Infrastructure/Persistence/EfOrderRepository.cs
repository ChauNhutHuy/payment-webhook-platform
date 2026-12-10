using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PayFlow.Application.Abstractions;
using PayFlow.Application.Exceptions;
using PayFlow.Domain.Entities;

namespace PayFlow.Infrastructure.Persistence;

public sealed class EfOrderRepository(PayFlowDbContext dbContext) : IOrderRepository
{
    private const int SqlServerUniqueIndexError = 2601;
    private const int SqlServerUniqueConstraintError = 2627;

    public Task<Order?> GetByCodeAsync(Guid tenantId, string orderCode, CancellationToken cancellationToken = default)
    {
        return dbContext.Orders
            .FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Code == orderCode, cancellationToken);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            var orderId = ex.Entries
                .Select(e => e.Entity)
                .OfType<Order>()
                .FirstOrDefault()?.Id;

            // Clear stale tracked Order and pending Added BankTransaction before retry.
            dbContext.ChangeTracker.Clear();
            throw new OrderConcurrencyConflictException(orderId, ex);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            var gatewayTxId = dbContext.ChangeTracker.Entries<BankTransaction>()
                .FirstOrDefault(e => e.State == EntityState.Added)?
                .Entity.GatewayTransactionId ?? string.Empty;

            throw new DuplicateGatewayTransactionException(gatewayTxId, ex);
        }
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        return ex.InnerException is SqlException sqlEx
            && sqlEx.Number is SqlServerUniqueIndexError or SqlServerUniqueConstraintError;
    }
}
