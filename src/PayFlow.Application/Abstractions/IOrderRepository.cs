using PayFlow.Domain.Entities;

namespace PayFlow.Application.Abstractions;

public interface IOrderRepository
{
    Task<Order?> GetByCodeAsync(Guid tenantId, string orderCode, CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}
