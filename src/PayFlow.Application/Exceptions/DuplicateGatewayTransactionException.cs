namespace PayFlow.Application.Exceptions;

public sealed class DuplicateGatewayTransactionException(string gatewayTransactionId, Exception innerException)
    : Exception($"Bank transaction with GatewayTransactionId '{gatewayTransactionId}' already exists.", innerException)
{
    public string GatewayTransactionId { get; } = gatewayTransactionId;
}
