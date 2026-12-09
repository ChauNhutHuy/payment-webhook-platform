using NSubstitute;
using NSubstitute.ExceptionExtensions;
using PayFlow.Application.Abstractions;
using PayFlow.Application.Exceptions;
using PayFlow.Application.UseCases.ProcessBankTransaction;
using PayFlow.Domain.Entities;
using PayFlow.Domain.Enums;
using Shouldly;

namespace PayFlow.Application.Tests;

public class ProcessBankTransactionHandlerTests
{
    private static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 7, 10, 0, 0, TimeSpan.FromHours(7));

    private readonly IOrderRepository _orderRepository = Substitute.For<IOrderRepository>();
    private readonly IBankTransactionRepository _bankTransactionRepository = Substitute.For<IBankTransactionRepository>();
    private readonly ProcessBankTransactionHandler _sut;

    public ProcessBankTransactionHandlerTests()
    {
        _sut = new ProcessBankTransactionHandler(_orderRepository, _bankTransactionRepository);
    }

    [Fact]
    public async Task HandleAsync_MatchingOrderAndExactAmount_UpdatesOrderAndSavesTransaction()
    {
        // Arrange
        var order = new Order(TenantId, "PF1001", 200_000m, BaseTime, TimeSpan.FromMinutes(15));
        _orderRepository.GetByCodeAsync(TenantId, "PF1001", Arg.Any<CancellationToken>()).Returns(order);

        var command = new ProcessBankTransactionCommand(
            TenantId, "TXN-001", 200_000m, "CHUYEN KHOAN PF1001", BaseTime.AddMinutes(5));

        // Act
        var result = await _sut.HandleAsync(command);

        // Assert
        result.Status.ShouldBe(ProcessTransactionStatus.Matched);
        result.ExtractedOrderCode.ShouldBe("PF1001");
        result.OrderId.ShouldBe(order.Id);
        result.PaymentOutcome.ShouldBe(PaymentOutcome.Paid);
        order.Status.ShouldBe(OrderStatus.Paid);
        await _bankTransactionRepository.Received(1).AddAsync(
            Arg.Is<BankTransaction>(t => t.GatewayTransactionId == "TXN-001" && t.Status == BankTransactionStatus.Matched),
            Arg.Any<CancellationToken>());
        await _orderRepository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_NoOrderCodeInContent_SavesUnmatchedTransactionWithoutOrderLookup()
    {
        var command = new ProcessBankTransactionCommand(
            TenantId, "TXN-002", 200_000m, "CHUYEN TIEN SAN CAU LONG", BaseTime.AddMinutes(5));

        var result = await _sut.HandleAsync(command);

        result.Status.ShouldBe(ProcessTransactionStatus.OrderCodeNotFound);
        await _orderRepository.DidNotReceiveWithAnyArgs().GetByCodeAsync(default, default!, default);
        await _bankTransactionRepository.Received(1).AddAsync(
            Arg.Is<BankTransaction>(t => t.GatewayTransactionId == "TXN-002" && t.Status == BankTransactionStatus.Unmatched),
            Arg.Any<CancellationToken>());
        await _orderRepository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_OrderNotFoundInTenant_SavesUnmatchedTransaction()
    {
        _orderRepository.GetByCodeAsync(TenantId, "PF9999", Arg.Any<CancellationToken>()).Returns((Order?)null);

        var command = new ProcessBankTransactionCommand(
            TenantId, "TXN-003", 200_000m, "THANH TOAN PF9999", BaseTime.AddMinutes(5));

        var result = await _sut.HandleAsync(command);

        result.Status.ShouldBe(ProcessTransactionStatus.OrderNotFound);
        result.ExtractedOrderCode.ShouldBe("PF9999");
        await _bankTransactionRepository.Received(1).AddAsync(
            Arg.Is<BankTransaction>(t => t.GatewayTransactionId == "TXN-003" && t.Status == BankTransactionStatus.Unmatched),
            Arg.Any<CancellationToken>());
        await _orderRepository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_DuplicatePaymentOnAlreadyPaidOrder_ReturnsRejectedAndLogsTransaction()
    {
        var order = new Order(TenantId, "PF1001", 200_000m, BaseTime, TimeSpan.FromMinutes(15));
        order.ApplyPayment(200_000m, BaseTime.AddMinutes(2));
        _orderRepository.GetByCodeAsync(TenantId, "PF1001", Arg.Any<CancellationToken>()).Returns(order);

        var command = new ProcessBankTransactionCommand(
            TenantId, "TXN-004", 200_000m, "CHUYEN KHOAN PF1001", BaseTime.AddMinutes(6));

        var result = await _sut.HandleAsync(command);

        result.Status.ShouldBe(ProcessTransactionStatus.Rejected);
        result.PaymentOutcome.ShouldBe(PaymentOutcome.AlreadyPaid);
        await _bankTransactionRepository.Received(1).AddAsync(
            Arg.Is<BankTransaction>(t => t.GatewayTransactionId == "TXN-004" && t.Status == BankTransactionStatus.Rejected),
            Arg.Any<CancellationToken>());
        await _orderRepository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_ExistingGatewayTransactionId_ReturnsDuplicateWithoutSaving()
    {
        _bankTransactionRepository.ExistsByGatewayTransactionIdAsync("TXN-DUP", Arg.Any<CancellationToken>())
            .Returns(true);

        var command = new ProcessBankTransactionCommand(
            TenantId, "TXN-DUP", 200_000m, "CHUYEN KHOAN PF1001", BaseTime.AddMinutes(5));

        var result = await _sut.HandleAsync(command);

        result.Status.ShouldBe(ProcessTransactionStatus.Duplicate);
        await _orderRepository.DidNotReceiveWithAnyArgs().GetByCodeAsync(default, default!, default);
        await _orderRepository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_ConcurrentUniqueConstraintViolation_ReturnsDuplicate()
    {
        var order = new Order(TenantId, "PF1001", 200_000m, BaseTime, TimeSpan.FromMinutes(15));
        _orderRepository.GetByCodeAsync(TenantId, "PF1001", Arg.Any<CancellationToken>()).Returns(order);
        _orderRepository.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new DuplicateGatewayTransactionException("TXN-RACE", new Exception("SQL 2601")));

        var command = new ProcessBankTransactionCommand(
            TenantId, "TXN-RACE", 200_000m, "CHUYEN KHOAN PF1001", BaseTime.AddMinutes(5));

        var result = await _sut.HandleAsync(command);

        result.Status.ShouldBe(ProcessTransactionStatus.Duplicate);
    }
}
