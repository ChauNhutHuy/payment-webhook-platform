using PayFlow.Domain.Enums;

namespace PayFlow.Application.UseCases.ProcessBankTransaction;

public sealed record ProcessBankTransactionCommand(
    Guid TenantId,
    string GatewayTransactionId,
    decimal Amount,
    string TransferContent,
    DateTimeOffset TransactionDate,
    string? ReferenceCode = null);

public enum ProcessTransactionStatus
{
    Matched,
    OrderCodeNotFound,
    OrderNotFound,
    Rejected,
    Duplicate
}

public sealed record ProcessBankTransactionResult(
    ProcessTransactionStatus Status,
    string? ExtractedOrderCode = null,
    Guid? OrderId = null,
    PaymentOutcome? PaymentOutcome = null);
