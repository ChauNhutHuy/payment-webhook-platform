using Microsoft.Extensions.Logging;
using PayFlow.Application.Abstractions;
using PayFlow.Application.Exceptions;
using PayFlow.Domain.Entities;
using PayFlow.Domain.Enums;
using PayFlow.Domain.Services;

namespace PayFlow.Application.UseCases.ProcessBankTransaction;

public sealed class ProcessBankTransactionHandler(
    IOrderRepository orderRepository,
    IBankTransactionRepository bankTransactionRepository,
    ILogger<ProcessBankTransactionHandler>? logger = null)
{
    private const int MaxConcurrencyRetries = 6;

    public async Task<ProcessBankTransactionResult> HandleAsync(
        ProcessBankTransactionCommand command,
        CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; attempt <= MaxConcurrencyRetries; attempt++)
        {
            try
            {
                return await HandleOnceAsync(command, cancellationToken);
            }
            catch (OrderConcurrencyConflictException ex) when (attempt < MaxConcurrencyRetries)
            {
                var delayMs = Random.Shared.Next(10, 40);
                logger?.LogWarning(
                    "RowVersion conflict on Order {OrderId} while processing GatewayTx {GatewayTxId} (attempt {Attempt}/{MaxRetries}). Retrying in {DelayMs}ms...",
                    ex.OrderId,
                    command.GatewayTransactionId,
                    attempt,
                    MaxConcurrencyRetries,
                    delayMs);

                await Task.Delay(delayMs, cancellationToken);
            }
            catch (OrderConcurrencyConflictException ex)
            {
                logger?.LogError(
                    ex,
                    "Order {OrderId} failed after {MaxRetries} concurrency retries for GatewayTx {GatewayTxId}.",
                    ex.OrderId,
                    MaxConcurrencyRetries,
                    command.GatewayTransactionId);
                throw;
            }
        }

        throw new InvalidOperationException("Unreachable concurrency retry loop exit.");
    }

    private async Task<ProcessBankTransactionResult> HandleOnceAsync(
        ProcessBankTransactionCommand command,
        CancellationToken cancellationToken)
    {
        // Fast-path idempotency check before doing domain work.
        // Database UNIQUE index on GatewayTransactionId remains the ultimate source of truth under concurrency.
        if (await bankTransactionRepository.ExistsByGatewayTransactionIdAsync(command.GatewayTransactionId, cancellationToken))
            return new ProcessBankTransactionResult(ProcessTransactionStatus.Duplicate);

        var orderCode = OrderCodeParser.Extract(command.TransferContent);
        if (orderCode is null)
        {
            return await PersistTransactionAndReturnAsync(
                command,
                BankTransactionStatus.Unmatched,
                matchedOrderId: null,
                new ProcessBankTransactionResult(ProcessTransactionStatus.OrderCodeNotFound),
                cancellationToken);
        }

        var order = await orderRepository.GetByCodeAsync(command.TenantId, orderCode, cancellationToken);
        if (order is null)
        {
            return await PersistTransactionAndReturnAsync(
                command,
                BankTransactionStatus.Unmatched,
                matchedOrderId: null,
                new ProcessBankTransactionResult(ProcessTransactionStatus.OrderNotFound, orderCode),
                cancellationToken);
        }

        var outcome = order.ApplyPayment(command.Amount, command.TransactionDate);

        var isRejected = outcome is PaymentOutcome.InvalidAmount
            or PaymentOutcome.AlreadyPaid
            or PaymentOutcome.Expired;

        var txStatus = isRejected ? BankTransactionStatus.Rejected : BankTransactionStatus.Matched;
        var resultStatus = isRejected ? ProcessTransactionStatus.Rejected : ProcessTransactionStatus.Matched;

        return await PersistTransactionAndReturnAsync(
            command,
            txStatus,
            order.Id,
            new ProcessBankTransactionResult(resultStatus, orderCode, order.Id, outcome),
            cancellationToken);
    }

    private async Task<ProcessBankTransactionResult> PersistTransactionAndReturnAsync(
        ProcessBankTransactionCommand command,
        BankTransactionStatus txStatus,
        Guid? matchedOrderId,
        ProcessBankTransactionResult result,
        CancellationToken cancellationToken)
    {
        var bankTransaction = new BankTransaction(
            command.TenantId,
            command.GatewayTransactionId,
            command.Amount,
            command.TransferContent,
            command.TransactionDate,
            txStatus,
            matchedOrderId,
            command.ReferenceCode);

        await bankTransactionRepository.AddAsync(bankTransaction, cancellationToken);

        try
        {
            await orderRepository.SaveChangesAsync(cancellationToken);
        }
        catch (DuplicateGatewayTransactionException)
        {
            // Concurrent duplicate webhook hit the SQL Server UNIQUE constraint.
            return new ProcessBankTransactionResult(ProcessTransactionStatus.Duplicate);
        }

        return result;
    }
}
