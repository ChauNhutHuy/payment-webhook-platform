using PayFlow.Domain.Enums;

namespace PayFlow.Application.UseCases.ProcessBankTransaction;

public sealed record ProcessBankTransactionCommand(
    Guid TenantId,
    string GatewayTransactionId,
    decimal Amount,
    string TransferContent,
    DateTimeOffset TransactionDate);

public enum ProcessTransactionStatus
{
    Matched,
    OrderCodeNotFound,
    OrderNotFound,
    Rejected
}

public sealed record ProcessBankTransactionResult(
    ProcessTransactionStatus Status,
    string? ExtractedOrderCode = null,
    Guid? OrderId = null,
    PaymentOutcome? PaymentOutcome = null);
