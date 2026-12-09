using MongoDB.Bson;
using MongoDB.Driver;
using PayFlow.Application.Abstractions;

namespace PayFlow.Infrastructure.Persistence;

public sealed class MongoRawWebhookStore(IMongoDatabase database) : IRawWebhookStore
{
    public const string CollectionName = "raw_webhooks";

    public Task SaveAsync(RawWebhookDocument document, CancellationToken cancellationToken = default)
    {
        var collection = database.GetCollection<BsonDocument>(CollectionName);

        var headersDoc = new BsonDocument();
        foreach (var (key, value) in document.Headers)
        {
            headersDoc[key] = value;
        }

        var bson = new BsonDocument
        {
            ["source"] = document.Source,
            ["rawPayload"] = document.RawPayload,
            ["headers"] = headersDoc,
            ["receivedAt"] = document.ReceivedAt.UtcDateTime
        };

        return collection.InsertOneAsync(bson, cancellationToken: cancellationToken);
    }
}

public sealed class NoOpRawWebhookStore : IRawWebhookStore
{
    public Task SaveAsync(RawWebhookDocument document, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
