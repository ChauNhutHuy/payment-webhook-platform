namespace PayFlow.Application.Abstractions;

public interface IWebhookMarkerStore
{
    Task MarkProcessedAsync(string gatewayTransactionId, string status, TimeSpan ttl, CancellationToken cancellationToken = default);
    Task<string?> GetStatusAsync(string gatewayTransactionId, CancellationToken cancellationToken = default);
}
