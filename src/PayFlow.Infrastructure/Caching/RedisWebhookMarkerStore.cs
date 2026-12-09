using PayFlow.Application.Abstractions;
using StackExchange.Redis;

namespace PayFlow.Infrastructure.Caching;

public sealed class RedisWebhookMarkerStore(IConnectionMultiplexer redis) : IWebhookMarkerStore
{
    public static string BuildKey(string gatewayTransactionId) => $"webhook:processed:{gatewayTransactionId}";

    public Task MarkProcessedAsync(
        string gatewayTransactionId,
        string status,
        TimeSpan ttl,
        CancellationToken cancellationToken = default)
    {
        var db = redis.GetDatabase();
        return db.StringSetAsync(BuildKey(gatewayTransactionId), status, ttl);
    }

    public async Task<string?> GetStatusAsync(string gatewayTransactionId, CancellationToken cancellationToken = default)
    {
        var db = redis.GetDatabase();
        var value = await db.StringGetAsync(BuildKey(gatewayTransactionId));
        return value.HasValue ? value.ToString() : null;
    }
}

public sealed class NoOpWebhookMarkerStore : IWebhookMarkerStore
{
    public Task MarkProcessedAsync(
        string gatewayTransactionId,
        string status,
        TimeSpan ttl,
        CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<string?> GetStatusAsync(string gatewayTransactionId, CancellationToken cancellationToken = default)
        => Task.FromResult<string?>(null);
}
