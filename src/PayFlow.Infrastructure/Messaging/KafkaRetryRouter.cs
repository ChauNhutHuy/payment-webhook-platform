using System.Text;
using Confluent.Kafka;

namespace PayFlow.Infrastructure.Messaging;

public sealed class KafkaRetryRouter(
    IProducer<string, string> producer,
    string retryTopic,
    string dltTopic,
    int maxRetries)
{
    public const string RetryCountHeader = "x-retry-count";
    public const string LastErrorHeader = "x-last-error";

    /// <summary>
    /// Processes a single consumed message. On failure, routes it to retryTopic (up to maxRetries)
    /// or dltTopic, then commits the consumer offset ONLY after processing or forwarding succeeds.
    /// </summary>
    public async Task ProcessMessageAsync(
        IConsumer<string, string> consumer,
        ConsumeResult<string, string> consumeResult,
        Func<ConsumeResult<string, string>, CancellationToken, Task> handler,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await handler(consumeResult, cancellationToken);
            consumer.Commit(consumeResult);
        }
        catch (Exception ex)
        {
            var currentRetries = GetRetryCount(consumeResult.Message.Headers);
            var nextRetries = currentRetries + 1;
            var targetTopic = nextRetries <= maxRetries ? retryTopic : dltTopic;

            var headers = new Headers
            {
                { RetryCountHeader, Encoding.UTF8.GetBytes(nextRetries.ToString()) },
                { LastErrorHeader, Encoding.UTF8.GetBytes(ex.Message) }
            };

            await producer.ProduceAsync(
                targetTopic,
                new Message<string, string>
                {
                    Key = consumeResult.Message.Key,
                    Value = consumeResult.Message.Value,
                    Headers = headers
                },
                cancellationToken);

            // Commit offset AFTER durable handoff to retry/DLT topic (at-least-once semantics).
            consumer.Commit(consumeResult);
        }
    }

    public static int GetRetryCount(Headers? headers)
    {
        if (headers is null)
            return 0;

        foreach (var header in headers)
        {
            if (header.Key.Equals(RetryCountHeader, StringComparison.OrdinalIgnoreCase))
            {
                var raw = Encoding.UTF8.GetString(header.GetValueBytes());
                return int.TryParse(raw, out var count) ? count : 0;
            }
        }

        return 0;
    }

    public static string? GetHeaderString(Headers? headers, string key)
    {
        if (headers is null)
            return null;

        foreach (var header in headers)
        {
            if (header.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                return Encoding.UTF8.GetString(header.GetValueBytes());
        }

        return null;
    }
}
