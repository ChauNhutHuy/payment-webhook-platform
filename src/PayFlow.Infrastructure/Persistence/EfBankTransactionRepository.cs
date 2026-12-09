using Microsoft.EntityFrameworkCore;
using PayFlow.Application.Abstractions;
using PayFlow.Domain.Entities;

namespace PayFlow.Infrastructure.Persistence;

public sealed class EfBankTransactionRepository(PayFlowDbContext dbContext) : IBankTransactionRepository
{
    public Task<bool> ExistsByGatewayTransactionIdAsync(string gatewayTransactionId, CancellationToken cancellationToken = default)
    {
        return dbContext.BankTransactions
            .AnyAsync(x => x.GatewayTransactionId == gatewayTransactionId, cancellationToken);
    }

    public Task AddAsync(BankTransaction transaction, CancellationToken cancellationToken = default)
    {
        dbContext.BankTransactions.Add(transaction);
        return Task.CompletedTask;
    }
}
