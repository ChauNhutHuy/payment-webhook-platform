using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PayFlow.Application.Abstractions;
using PayFlow.Application.UseCases.ProcessBankTransaction;

namespace PayFlow.Api.Endpoints;

public static class WebhookEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly HashSet<string> SensitiveHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "X-Api-Key",
        "Authorization",
        "Cookie"
    };

    public static IEndpointRouteBuilder MapWebhookEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/webhooks/sepay", HandleSePayWebhookAsync)
            .WithName("ReceiveSePayWebhook");

        return endpoints;
    }

    private static async Task<IResult> HandleSePayWebhookAsync(
        HttpRequest httpRequest,
        IConfiguration configuration,
        IRawWebhookStore rawWebhookStore,
        IWebhookMarkerStore markerStore,
        ProcessBankTransactionHandler handler,
        CancellationToken cancellationToken)
    {
        var expectedApiKey = configuration["Webhook:ApiKey"];
        if (string.IsNullOrWhiteSpace(expectedApiKey))
            return Results.Problem("Webhook API key is not configured.", statusCode: StatusCodes.Status500InternalServerError);

        if (!httpRequest.Headers.TryGetValue("X-Api-Key", out var providedApiKey)
            || !FixedTimeEquals(providedApiKey.ToString(), expectedApiKey))
        {
            return Results.Unauthorized();
        }

        string rawBody;
        using (var reader = new StreamReader(httpRequest.Body, Encoding.UTF8))
        {
            rawBody = await reader.ReadToEndAsync(cancellationToken);
        }

        // Persist raw webhook to MongoDB for audit (never store sensitive auth headers).
        var sanitizedHeaders = httpRequest.Headers
            .Where(h => !SensitiveHeaders.Contains(h.Key))
            .ToDictionary(h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase);

        await rawWebhookStore.SaveAsync(
            new RawWebhookDocument("SePay", rawBody, sanitizedHeaders, DateTimeOffset.UtcNow),
            cancellationToken);

        SePayWebhookRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<SePayWebhookRequest>(rawBody, JsonOptions);
        }
        catch (JsonException)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["body"] = ["Invalid JSON payload."]
            });
        }

        if (request is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["body"] = ["Request body is required."]
            });
        }

        var errors = ValidateRequest(request);
        if (errors.Count > 0)
            return Results.ValidationProblem(errors);

        var command = new ProcessBankTransactionCommand(
            request.TenantId,
            request.GatewayTransactionId,
            request.Amount,
            request.TransferContent,
            request.TransactionDate,
            request.ReferenceCode);

        var result = await handler.HandleAsync(command, cancellationToken);

        await markerStore.MarkProcessedAsync(
            request.GatewayTransactionId,
            result.Status.ToString(),
            TimeSpan.FromMinutes(5),
            cancellationToken);

        return Results.Ok(new SePayWebhookResponse(
            result.Status.ToString(),
            result.ExtractedOrderCode,
            result.OrderId,
            result.PaymentOutcome?.ToString()));
    }

    private static Dictionary<string, string[]> ValidateRequest(SePayWebhookRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (request.TenantId == Guid.Empty)
            errors["tenantId"] = ["TenantId is required."];

        if (string.IsNullOrWhiteSpace(request.GatewayTransactionId))
            errors["gatewayTransactionId"] = ["GatewayTransactionId is required."];

        if (request.Amount <= 0)
            errors["amount"] = ["Amount must be greater than zero."];

        if (string.IsNullOrWhiteSpace(request.TransferContent))
            errors["transferContent"] = ["TransferContent is required."];

        if (request.TransactionDate == default)
            errors["transactionDate"] = ["TransactionDate is required."];

        return errors;
    }

    private static bool FixedTimeEquals(string actual, string expected)
    {
        var actualBytes = Encoding.UTF8.GetBytes(actual);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        return actualBytes.Length == expectedBytes.Length
            && CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }
}

public sealed record SePayWebhookRequest(
    Guid TenantId,
    string GatewayTransactionId,
    decimal Amount,
    string TransferContent,
    DateTimeOffset TransactionDate,
    string? ReferenceCode = null);

public sealed record SePayWebhookResponse(
    string Status,
    string? ExtractedOrderCode,
    Guid? OrderId,
    string? PaymentOutcome);
