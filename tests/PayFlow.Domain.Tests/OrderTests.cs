using PayFlow.Domain.Entities;
using PayFlow.Domain.Enums;
using Shouldly;

namespace PayFlow.Domain.Tests;

public class OrderTests
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 7, 10, 0, 0, TimeSpan.FromHours(7));

    private static Order CreateOrder(decimal amount = 200_000m, int expiresInMinutes = 15) =>
        new(TenantId, "pf1001", amount, BaseTime, TimeSpan.FromMinutes(expiresInMinutes));

    [Fact]
    public void ApplyPayment_ExactAmountBeforeExpiry_MarksOrderAsPaid()
    {
        // Arrange
        var order = CreateOrder(200_000m);
        var paidAt = BaseTime.AddMinutes(5);

        // Act
        var outcome = order.ApplyPayment(200_000m, paidAt);

        // Assert
        outcome.ShouldBe(PaymentOutcome.Paid);
        order.Status.ShouldBe(OrderStatus.Paid);
        order.PaidAmount.ShouldBe(200_000m);
        order.PaidAt.ShouldBe(paidAt);
    }

    [Fact]
    public void ApplyPayment_UnderpaidThenTopUp_TransitionsFromUnderpaidToPaid()
    {
        // Arrange
        var order = CreateOrder(200_000m);

        // Act 1: partial payment
        var first = order.ApplyPayment(150_000m, BaseTime.AddMinutes(3));

        // Assert 1
        first.ShouldBe(PaymentOutcome.Underpaid);
        order.Status.ShouldBe(OrderStatus.Underpaid);
        order.PaidAmount.ShouldBe(150_000m);
        order.PaidAt.ShouldBeNull();

        // Act 2: top-up remaining 50_000
        var topUpTime = BaseTime.AddMinutes(5);
        var second = order.ApplyPayment(50_000m, topUpTime);

        // Assert 2
        second.ShouldBe(PaymentOutcome.Paid);
        order.Status.ShouldBe(OrderStatus.Paid);
        order.PaidAmount.ShouldBe(200_000m);
        order.PaidAt.ShouldBe(topUpTime);
    }

    [Fact]
    public void ApplyPayment_Overpaid_MarksOrderAsOverpaid()
    {
        var order = CreateOrder(200_000m);
        var paidAt = BaseTime.AddMinutes(2);

        var outcome = order.ApplyPayment(250_000m, paidAt);

        outcome.ShouldBe(PaymentOutcome.Overpaid);
        order.Status.ShouldBe(OrderStatus.Overpaid);
        order.PaidAmount.ShouldBe(250_000m);
        order.PaidAt.ShouldBe(paidAt);
    }

    [Fact]
    public void ApplyPayment_AfterExpiry_MarksOrderAsExpiredAndDoesNotAddAmount()
    {
        var order = CreateOrder(200_000m, expiresInMinutes: 15);
        var lateTime = BaseTime.AddMinutes(15).AddSeconds(1);

        var outcome = order.ApplyPayment(200_000m, lateTime);

        outcome.ShouldBe(PaymentOutcome.Expired);
        order.Status.ShouldBe(OrderStatus.Expired);
        order.PaidAmount.ShouldBe(0m);
        order.PaidAt.ShouldBeNull();
    }

    [Fact]
    public void ApplyPayment_AtExactExpiryTimestamp_IsStillValid()
    {
        var order = CreateOrder(200_000m, expiresInMinutes: 15);
        var exactExpiry = BaseTime.AddMinutes(15);

        var outcome = order.ApplyPayment(200_000m, exactExpiry);

        outcome.ShouldBe(PaymentOutcome.Paid);
        order.Status.ShouldBe(OrderStatus.Paid);
    }

    [Fact]
    public void ApplyPayment_DuplicateAfterPaidEvenAfterExpiry_ReturnsAlreadyPaidWithoutMutating()
    {
        // Arrange: pay on time first
        var order = CreateOrder(200_000m, expiresInMinutes: 15);
        var firstPaidAt = BaseTime.AddMinutes(5);
        order.ApplyPayment(200_000m, firstPaidAt);

        // Act: duplicate webhook arrives AFTER order expiry
        var duplicateOutcome = order.ApplyPayment(200_000m, BaseTime.AddMinutes(30));

        // Assert: must stay Paid, not turn into Expired, and PaidAmount must not double
        duplicateOutcome.ShouldBe(PaymentOutcome.AlreadyPaid);
        order.Status.ShouldBe(OrderStatus.Paid);
        order.PaidAmount.ShouldBe(200_000m);
        order.PaidAt.ShouldBe(firstPaidAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-50000)]
    public void ApplyPayment_NonPositiveAmount_ReturnsInvalidAmount(decimal invalidAmount)
    {
        var order = CreateOrder(200_000m);

        var outcome = order.ApplyPayment(invalidAmount, BaseTime.AddMinutes(1));

        outcome.ShouldBe(PaymentOutcome.InvalidAmount);
        order.Status.ShouldBe(OrderStatus.Pending);
        order.PaidAmount.ShouldBe(0m);
    }
}
