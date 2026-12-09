using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using PayFlow.Api.Endpoints;
using Shouldly;

namespace PayFlow.IntegrationTests.Chaos;

/// <summary>
/// Week 5 Chaos Experiment: simulates SQL Server being unreachable / disconnected during a webhook request.
/// Verifies the API returns 500 (never swallows DB errors with a false 200 OK) so the gateway retries safely.
/// </summary>
public sealed class DatabaseFailureChaosTests
{
    [Fact]
    public async Task PostWebhook_WhenSqlServerIsUnreachable_Returns500AndDoesNotFalseAcknowledge()
    {
        const string apiKey = "chaos-test-key";

        await using var brokenDbFactory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                // Point to a closed local port with a short 2-second timeout to simulate DB outage.
                builder.UseSetting(
                    "ConnectionStrings:SqlServer",
                    "Server=127.0.0.1,19999;Database=PayFlowChaos;User Id=sa;Password=Broken_123!;TrustServerCertificate=True;Connect Timeout=2;");
                builder.UseSetting("Webhook:ApiKey", apiKey);
            });

        using var client = brokenDbFactory.CreateClient();

        var payload = new SePayWebhookRequest(
            Guid.NewGuid(),
            $"SEPAY-CHAOS-{Guid.NewGuid():N}",
            300_000m,
            "CHUYEN KHOAN PF8888",
            DateTimeOffset.UtcNow);

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/webhooks/sepay")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Add("X-Api-Key", apiKey);

        using var response = await client.SendAsync(request);

        // Critical invariant: API must fail loudly (500) so SePay retries later rather than dropping the payment.
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
    }
}
