using PayFlow.Application.Abstractions;
using PayFlow.Domain.Enums;
using PayFlow.Domain.Services;

namespace PayFlow.Application.UseCases.ProcessBankTransaction;

public sealed class ProcessBankTransactionHandler(IOrderRepository orderRepository)
{
    public async Task<ProcessBankTransactionResult> HandleAsync(
        ProcessBankTransactionCommand command,
        CancellationToken cancellationToken = default)
    {
        var orderCode = OrderCodeParser.Extract(command.TransferContent);
        if (orderCode is null)
            return new ProcessBankTransactionResult(ProcessTransactionStatus.OrderCodeNotFound);

        var order = await orderRepository.GetByCodeAsync(command.TenantId, orderCode, cancellationToken);
        if (order is null)
            return new ProcessBankTransactionResult(ProcessTransactionStatus.OrderNotFound, orderCode);

        var outcome = order.ApplyPayment(command.Amount, command.TransactionDate);

        if (outcome is PaymentOutcome.InvalidAmount or PaymentOutcome.AlreadyPaid)
        {
            return new ProcessBankTransactionResult(
                ProcessTransactionStatus.Rejected,
                orderCode,
                order.Id,
                outcome);
        }

        await orderRepository.SaveChangesAsync(cancellationToken);

        var status = outcome == PaymentOutcome.Expired
            ? ProcessTransactionStatus.Rejected
            : ProcessTransactionStatus.Matched;

        return new ProcessBankTransactionResult(status, orderCode, order.Id, outcome);
    }
}
