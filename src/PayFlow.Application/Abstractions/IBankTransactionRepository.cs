using PayFlow.Domain.Entities;

namespace PayFlow.Application.Abstractions;

public interface IBankTransactionRepository
{
    Task<bool> ExistsByGatewayTransactionIdAsync(string gatewayTransactionId, CancellationToken cancellationToken = default);
    Task AddAsync(BankTransaction transaction, CancellationToken cancellationToken = default);
}
