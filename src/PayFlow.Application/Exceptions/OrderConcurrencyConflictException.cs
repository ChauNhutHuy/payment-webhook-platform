namespace PayFlow.Application.Exceptions;

public sealed class OrderConcurrencyConflictException(Guid? orderId, Exception innerException)
    : Exception(
        $"Concurrency conflict while updating Order '{orderId}' (RowVersion mismatch — another transaction modified it concurrently).",
        innerException)
{
    public Guid? OrderId { get; } = orderId;
}
