using PayFlow.Domain.Enums;

namespace PayFlow.Domain.Entities;

public class Order
{
    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public decimal PaidAmount { get; private set; }
    public OrderStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? PaidAt { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    // Needed by EF Core later (Week 6)
    private Order() { }

    public Order(Guid tenantId, string code, decimal amount, DateTimeOffset createdAt, TimeSpan expiresIn)
    {
        if (tenantId == Guid.Empty)
            throw new ArgumentException("TenantId cannot be empty.", nameof(tenantId));
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Order code cannot be empty.", nameof(code));
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Order amount must be greater than zero.");
        if (expiresIn <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(expiresIn), "Expiration duration must be positive.");

        Id = Guid.NewGuid();
        TenantId = tenantId;
        Code = code.Trim().ToUpperInvariant();
        Amount = amount;
        PaidAmount = 0m;
        Status = OrderStatus.Pending;
        CreatedAt = createdAt;
        ExpiresAt = createdAt.Add(expiresIn);
    }

    public PaymentOutcome ApplyPayment(decimal paidAmount, DateTimeOffset paidAt)
    {
        if (paidAmount <= 0)
            return PaymentOutcome.InvalidAmount;

        // Check AlreadyPaid BEFORE Expired so a late duplicate webhook does not corrupt a Paid order.
        if (Status is OrderStatus.Paid or OrderStatus.Overpaid)
            return PaymentOutcome.AlreadyPaid;

        if (Status == OrderStatus.Expired || paidAt > ExpiresAt)
        {
            Status = OrderStatus.Expired;
            return PaymentOutcome.Expired;
        }

        PaidAmount += paidAmount;

        if (PaidAmount < Amount)
        {
            Status = OrderStatus.Underpaid;
            return PaymentOutcome.Underpaid;
        }

        PaidAt = paidAt;

        if (PaidAmount == Amount)
        {
            Status = OrderStatus.Paid;
            return PaymentOutcome.Paid;
        }

        Status = OrderStatus.Overpaid;
        return PaymentOutcome.Overpaid;
    }
}
