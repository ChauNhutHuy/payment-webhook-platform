using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;
using PayFlow.Api.Endpoints;
using PayFlow.Application.Abstractions;
using PayFlow.Domain.Entities;
using PayFlow.Domain.Enums;
using PayFlow.Infrastructure.Persistence;
using PayFlow.IntegrationTests.Infrastructure;
using Shouldly;

namespace PayFlow.IntegrationTests.Webhooks;

[Collection(PayFlowIntegrationCollection.Name)]
public sealed class SePayWebhookTests(PayFlowWebApplicationFactory factory)
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task PostWebhook_ValidPayloadMatchingOrder_PersistsSqlMongoAndRedis()
    {
        // Arrange — isolated tenant, order code, and gateway tx id for this test
        var tenantId = Guid.NewGuid();
        var orderCode = $"PF{Random.Shared.Next(100000, 999999)}";
        var gatewayTxId = $"SEPAY-{Guid.NewGuid():N}";
        var now = DateTimeOffset.UtcNow;

        var order = new Order(tenantId, orderCode, 250_000m, now, TimeSpan.FromMinutes(15));
        await SeedOrderAsync(order);

        var payload = new SePayWebhookRequest(
            tenantId,
            gatewayTxId,
            250_000m,
            $"CHUYEN KHOAN SAN CAU LONG {orderCode}",
            now.AddMinutes(3),
            "FT2612090001");

        // Act
        using var response = await PostWebhookAsync(payload);

        // Assert HTTP
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<SePayWebhookResponse>();
        body.ShouldNotBeNull();
        body.Status.ShouldBe("Matched");
        body.ExtractedOrderCode.ShouldBe(orderCode);
        body.OrderId.ShouldBe(order.Id);
        body.PaymentOutcome.ShouldBe("Paid");

        // Assert 1: SQL Server (Order updated + BankTransaction persisted)
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PayFlowDbContext>();

        var persistedOrder = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == order.Id);
        persistedOrder.Status.ShouldBe(OrderStatus.Paid);
        persistedOrder.PaidAmount.ShouldBe(250_000m);

        var persistedTx = await db.BankTransactions.AsNoTracking()
            .SingleAsync(x => x.GatewayTransactionId == gatewayTxId);
        persistedTx.TenantId.ShouldBe(tenantId);
        persistedTx.MatchedOrderId.ShouldBe(order.Id);
        persistedTx.Status.ShouldBe(BankTransactionStatus.Matched);
        persistedTx.Amount.ShouldBe(250_000m);

        // Assert 2: MongoDB (raw_webhooks audit stored WITHOUT sensitive X-Api-Key header)
        var mongoDb = scope.ServiceProvider.GetRequiredService<IMongoDatabase>();
        var rawCollection = mongoDb.GetCollection<BsonDocument>(MongoRawWebhookStore.CollectionName);
        var rawDoc = await rawCollection
            .Find(Builders<BsonDocument>.Filter.Regex("rawPayload", new BsonRegularExpression(gatewayTxId)))
            .SingleOrDefaultAsync();

        rawDoc.ShouldNotBeNull();
        rawDoc["source"].AsString.ShouldBe("SePay");
        rawDoc["headers"].AsBsonDocument.Contains("X-Api-Key").ShouldBeFalse();

        // Assert 3: Redis (processed marker cached with TTL)
        var markerStore = scope.ServiceProvider.GetRequiredService<IWebhookMarkerStore>();
        var cachedStatus = await markerStore.GetStatusAsync(gatewayTxId);
        cachedStatus.ShouldBe("Matched");
    }

    [Fact]
    public async Task PostWebhook_SameWebhookSentTwice_CreatesOnlyOneTransactionAndUpdatesOrderOnce()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var orderCode = $"PF{Random.Shared.Next(100000, 999999)}";
        var gatewayTxId = $"SEPAY-DUP-{Guid.NewGuid():N}";
        var now = DateTimeOffset.UtcNow;

        var order = new Order(tenantId, orderCode, 200_000m, now, TimeSpan.FromMinutes(15));
        await SeedOrderAsync(order);

        var payload = new SePayWebhookRequest(
            tenantId,
            gatewayTxId,
            200_000m,
            $"THANH TOAN {orderCode}",
            now.AddMinutes(2));

        // Act — send exact same webhook twice
        using var firstResponse = await PostWebhookAsync(payload);
        using var secondResponse = await PostWebhookAsync(payload);

        // Assert HTTP
        firstResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        secondResponse.StatusCode.ShouldBe(HttpStatusCode.OK);

        var firstBody = await firstResponse.Content.ReadFromJsonAsync<SePayWebhookResponse>();
        var secondBody = await secondResponse.Content.ReadFromJsonAsync<SePayWebhookResponse>();

        firstBody!.Status.ShouldBe("Matched");
        secondBody!.Status.ShouldBe("Duplicate");

        // Assert real SQL Server state — strictly 1 transaction row, no double-credit
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PayFlowDbContext>();

        var txCount = await db.BankTransactions.AsNoTracking()
            .CountAsync(x => x.GatewayTransactionId == gatewayTxId);
        txCount.ShouldBe(1);

        var persistedOrder = await db.Orders.AsNoTracking().SingleAsync(x => x.Id == order.Id);
        persistedOrder.Status.ShouldBe(OrderStatus.Paid);
        persistedOrder.PaidAmount.ShouldBe(200_000m);
    }

    [Fact]
    public async Task PostWebhook_SameWebhookSentConcurrently_EnforcesIdempotencyWithoutServerError()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var orderCode = $"PF{Random.Shared.Next(100000, 999999)}";
        var gatewayTxId = $"SEPAY-RACE-{Guid.NewGuid():N}";
        var now = DateTimeOffset.UtcNow;

        var order = new Order(tenantId, orderCode, 150_000m, now, TimeSpan.FromMinutes(15));
        await SeedOrderAsync(order);

        var payload = new SePayWebhookRequest(
            tenantId,
            gatewayTxId,
            150_000m,
            $"CK {orderCode}",
            now.AddMinutes(1));

        // Act — fire two identical webhook requests in parallel
        var responses = await Task.WhenAll(
            PostWebhookAsync(payload),
            PostWebhookAsync(payload));

        // Assert — both succeed gracefully (200 OK), one Matched and one Duplicate
        responses.Select(r => r.StatusCode).ShouldAllBe(code => code == HttpStatusCode.OK);

        var bodies = await Task.WhenAll(
            responses[0].Content.ReadFromJsonAsync<SePayWebhookResponse>(),
            responses[1].Content.ReadFromJsonAsync<SePayWebhookResponse>());

        bodies.Select(b => b!.Status).OrderBy(s => s).ShouldBe(["Duplicate", "Matched"]);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PayFlowDbContext>();

        var txCount = await db.BankTransactions.AsNoTracking()
            .CountAsync(x => x.GatewayTransactionId == gatewayTxId);
        txCount.ShouldBe(1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("wrong-api-key")]
    public async Task PostWebhook_MissingOrInvalidApiKey_Returns401Unauthorized(string? apiKey)
    {
        var payload = new SePayWebhookRequest(
            Guid.NewGuid(),
            $"SEPAY-UNAUTH-{Guid.NewGuid():N}",
            100_000m,
            "CHUYEN KHOAN PF1234",
            DateTimeOffset.UtcNow);

        using var response = await PostWebhookAsync(payload, apiKey);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task PostWebhook_MissingRequiredFields_Returns400BadRequest()
    {
        var invalidPayload = new SePayWebhookRequest(
            Guid.Empty,
            string.Empty,
            0m,
            string.Empty,
            default);

        using var response = await PostWebhookAsync(invalidPayload);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task PostWebhook_MalformedJsonPayload_Returns400BadRequest()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/sepay")
        {
            Content = new StringContent("{ this is not valid json", Encoding.UTF8, "application/json")
        };
        request.Headers.Add("X-Api-Key", PayFlowWebApplicationFactory.TestWebhookApiKey);

        using var response = await _client.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private async Task SeedOrderAsync(Order order)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PayFlowDbContext>();
        db.Orders.Add(order);
        await db.SaveChangesAsync();
    }

    private Task<HttpResponseMessage> PostWebhookAsync(
        SePayWebhookRequest payload,
        string? apiKey = PayFlowWebApplicationFactory.TestWebhookApiKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/sepay")
        {
            Content = JsonContent.Create(payload)
        };

        if (apiKey is not null)
            request.Headers.Add("X-Api-Key", apiKey);

        return _client.SendAsync(request);
    }
    [Fact]
    public async Task PostWebhook_MultiplePartialPaymentsSentConcurrently_AccumulatesAllWithoutLostUpdate()
    {
        // Given
        var tenantId = Guid.NewGuid();
        var orderCode = $"PF{Random.Shared.Next(100000, 999999)}";
        var now = DateTimeOffset.UtcNow;
        var order = new Order(tenantId, orderCode, 250_000m, now, TimeSpan.FromMinutes(15));
        await SeedOrderAsync(order);
        var payloads = Enumerable.Range(1, 5)
            .Select(i => new SePayWebhookRequest(
                tenantId,
                $"SEPAY-CONC-{i}-{Guid.NewGuid():N}",
                50_000m,
                $"CHUYEN KHOAN LAN {i} {orderCode}",
                now.AddMinutes(i)))
            .ToArray();
        // When
        var responses = await Task.WhenAll(payloads.Select(p => PostWebhookAsync(p)));
        // Then
        responses.Select(r => r.StatusCode).ShouldAllBe(code => code == HttpStatusCode.OK);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PayFlowDbContext>();
        var txCount = await db.BankTransactions.AsNoTracking()
            .CountAsync(x => x.MatchedOrderId == order.Id);

        txCount.ShouldBe(5);

        var persistedOrder = await db.Orders.AsNoTracking()
            .SingleAsync(x => x.Id == order.Id);
        persistedOrder.PaidAmount.ShouldBe(250_000m);
        persistedOrder.Status.ShouldBe(OrderStatus.Paid);
    }
}
