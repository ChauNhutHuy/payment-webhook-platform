namespace PayFlow.Application.Abstractions;

public sealed record RawWebhookDocument(
    string Source,
    string RawPayload,
    Dictionary<string, string> Headers,
    DateTimeOffset ReceivedAt);

public interface IRawWebhookStore
{
    Task SaveAsync(RawWebhookDocument document, CancellationToken cancellationToken = default);
}
