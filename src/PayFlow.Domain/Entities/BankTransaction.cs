using PayFlow.Domain.Enums;

namespace PayFlow.Domain.Entities;

public class BankTransaction
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string GatewayTransactionId { get; private set; } = string.Empty;
    public string? ReferenceCode { get; private set; }
    public decimal Amount { get; private set; }
    public string Content { get; private set; } = string.Empty;
    public DateTimeOffset TransactionDate { get; private set; }
    public Guid? MatchedOrderId { get; private set; }
    public BankTransactionStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    // Needed by EF Core
    private BankTransaction() { }

    public BankTransaction(
        Guid tenantId,
        string gatewayTransactionId,
        decimal amount,
        string content,
        DateTimeOffset transactionDate,
        BankTransactionStatus status,
        Guid? matchedOrderId = null,
        string? referenceCode = null,
        DateTimeOffset? createdAt = null)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        if (string.IsNullOrWhiteSpace(gatewayTransactionId))
            throw new ArgumentException("GatewayTransactionId cannot be empty.", nameof(gatewayTransactionId));

        Id = Guid.NewGuid();
        TenantId = tenantId;
        GatewayTransactionId = gatewayTransactionId.Trim();
        ReferenceCode = referenceCode?.Trim();
        Amount = amount;
        Content = content ?? string.Empty;
        TransactionDate = transactionDate;
        Status = status;
        MatchedOrderId = matchedOrderId;
        CreatedAt = createdAt ?? DateTimeOffset.UtcNow;
    }
}
