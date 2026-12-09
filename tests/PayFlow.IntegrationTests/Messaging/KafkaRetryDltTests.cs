using Confluent.Kafka;
using Confluent.Kafka.Admin;
using PayFlow.Infrastructure.Messaging;
using Shouldly;
using Testcontainers.Kafka;

namespace PayFlow.IntegrationTests.Messaging;

public sealed class KafkaContainerFixture : IAsyncLifetime
{
    private readonly KafkaContainer _kafkaContainer = new KafkaBuilder("confluentinc/cp-kafka:7.6.0")
        .Build();

    public string BootstrapServers => _kafkaContainer.GetBootstrapAddress();

    public Task InitializeAsync() => _kafkaContainer.StartAsync();

    public Task DisposeAsync() => _kafkaContainer.DisposeAsync().AsTask();
}

public sealed class KafkaRetryDltTests(KafkaContainerFixture kafka) : IClassFixture<KafkaContainerFixture>
{
    [Fact]
    public async Task ProduceAndConsume_PaymentConfirmed_DeliversMessageWithMatchingKeyAndPayload()
    {
        var runId = Guid.NewGuid().ToString("N")[..8];
        var topic = $"payment.confirmed.{runId}";
        await CreateTopicsAsync(topic);

        var orderKey = $"order-{runId}";
        var payload = $"{{\"orderId\":\"{orderKey}\",\"amount\":250000}}";

        using var producer = CreateProducer();
        var delivery = await producer.ProduceAsync(topic, new Message<string, string>
        {
            Key = orderKey,
            Value = payload
        });
        delivery.Status.ShouldBe(PersistenceStatus.Persisted);

        using var consumer = CreateConsumer($"group-happy-{runId}");
        consumer.Subscribe(topic);

        var received = ConsumeOneWithTimeout(consumer, TimeSpan.FromSeconds(15));
        received.ShouldNotBeNull();
        received.Message.Key.ShouldBe(orderKey);
        received.Message.Value.ShouldBe(payload);
        consumer.Commit(received);
    }

    [Fact]
    public async Task ConsumerFailsRepeatedly_RoutesMessageToRetryTopicThenDltWithErrorHeaders()
    {
        var runId = Guid.NewGuid().ToString("N")[..8];
        var mainTopic = $"notification.requested.{runId}";
        var retryTopic = $"notification.retry.1.{runId}";
        var dltTopic = $"notification.dlt.{runId}";
        await CreateTopicsAsync(mainTopic, retryTopic, dltTopic);

        var key = $"order-{runId}";
        var payload = $"{{\"orderId\":\"{key}\",\"channel\":\"Zalo\"}}";

        using var producer = CreateProducer();
        await producer.ProduceAsync(mainTopic, new Message<string, string> { Key = key, Value = payload });

        var router = new KafkaRetryRouter(producer, retryTopic, dltTopic, maxRetries: 1);

        // Step 1: Main consumer fails -> router forwards message to retryTopic with x-retry-count = 1
        using (var mainConsumer = CreateConsumer($"group-main-{runId}"))
        {
            mainConsumer.Subscribe(mainTopic);
            var msg = ConsumeOneWithTimeout(mainConsumer, TimeSpan.FromSeconds(15));
            msg.ShouldNotBeNull();

            await router.ProcessMessageAsync(
                mainConsumer,
                msg,
                (_, _) => throw new InvalidOperationException("Zalo API 503 Service Unavailable"));
        }

        // Step 2: Retry consumer reads from retryTopic, verifies header, fails again -> router forwards to DLT
        using (var retryConsumer = CreateConsumer($"group-retry-{runId}"))
        {
            retryConsumer.Subscribe(retryTopic);
            var retryMsg = ConsumeOneWithTimeout(retryConsumer, TimeSpan.FromSeconds(15));
            retryMsg.ShouldNotBeNull();
            retryMsg.Message.Key.ShouldBe(key);
            KafkaRetryRouter.GetRetryCount(retryMsg.Message.Headers).ShouldBe(1);
            KafkaRetryRouter.GetHeaderString(retryMsg.Message.Headers, KafkaRetryRouter.LastErrorHeader)
                .ShouldBe("Zalo API 503 Service Unavailable");

            await router.ProcessMessageAsync(
                retryConsumer,
                retryMsg,
                (_, _) => throw new InvalidOperationException("Zalo API 503 Persistent Outage"));
        }

        // Step 3: DLT consumer verifies dead-lettered message carries final retry count & error reason
        using (var dltConsumer = CreateConsumer($"group-dlt-{runId}"))
        {
            dltConsumer.Subscribe(dltTopic);
            var dltMsg = ConsumeOneWithTimeout(dltConsumer, TimeSpan.FromSeconds(15));
            dltMsg.ShouldNotBeNull();
            dltMsg.Message.Key.ShouldBe(key);
            dltMsg.Message.Value.ShouldBe(payload);
            KafkaRetryRouter.GetRetryCount(dltMsg.Message.Headers).ShouldBe(2);
            KafkaRetryRouter.GetHeaderString(dltMsg.Message.Headers, KafkaRetryRouter.LastErrorHeader)
                .ShouldBe("Zalo API 503 Persistent Outage");
            dltConsumer.Commit(dltMsg);
        }
    }

    private async Task CreateTopicsAsync(params string[] topics)
    {
        using var admin = new AdminClientBuilder(new AdminClientConfig
        {
            BootstrapServers = kafka.BootstrapServers
        }).Build();

        var specs = topics.Select(t => new TopicSpecification
        {
            Name = t,
            NumPartitions = 1,
            ReplicationFactor = 1
        });

        await admin.CreateTopicsAsync(specs);
    }

    private IProducer<string, string> CreateProducer()
    {
        return new ProducerBuilder<string, string>(new ProducerConfig
        {
            BootstrapServers = kafka.BootstrapServers,
            Acks = Acks.All,
            EnableIdempotence = true
        }).Build();
    }

    private IConsumer<string, string> CreateConsumer(string groupId)
    {
        return new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = kafka.BootstrapServers,
            GroupId = groupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false
        }).Build();
    }

    private static ConsumeResult<string, string>? ConsumeOneWithTimeout(
        IConsumer<string, string> consumer,
        TimeSpan timeout)
    {
        var deadline = DateTimeOffset.UtcNow.Add(timeout);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var result = consumer.Consume(TimeSpan.FromMilliseconds(500));
            if (result is not null)
                return result;
        }

        return null;
    }
}
