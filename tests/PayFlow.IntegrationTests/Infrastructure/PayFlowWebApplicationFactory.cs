using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PayFlow.Infrastructure.Persistence;
using Testcontainers.MongoDb;
using Testcontainers.MsSql;
using Testcontainers.Redis;

namespace PayFlow.IntegrationTests.Infrastructure;

public sealed class PayFlowWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string TestWebhookApiKey = "test-sepay-secret-key-2026";
    public const string TestMongoDatabaseName = "payflow_tests";

    private readonly MsSqlContainer _sqlContainer = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-CU14-ubuntu-22.04")
        .Build();

    private readonly MongoDbContainer _mongoContainer = new MongoDbBuilder("mongo:7")
        .Build();

    private readonly RedisContainer _redisContainer = new RedisBuilder("redis:7-alpine")
        .Build();

    private string _sqlConnectionString = string.Empty;
    private string _mongoConnectionString = string.Empty;
    private string _redisConnectionString = string.Empty;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // UseSetting applies BEFORE Program.cs runs WebApplication.CreateBuilder(args),
        // so DI registrations receive the dynamic Testcontainers endpoints.
        builder.UseSetting("ConnectionStrings:SqlServer", _sqlConnectionString);
        builder.UseSetting("ConnectionStrings:MongoDb", _mongoConnectionString);
        builder.UseSetting("MongoDb:DatabaseName", TestMongoDatabaseName);
        builder.UseSetting("ConnectionStrings:Redis", _redisConnectionString);
        builder.UseSetting("Webhook:ApiKey", TestWebhookApiKey);
    }

    public async Task InitializeAsync()
    {
        // Start SQL Server, MongoDB, and Redis containers in parallel to minimize cold-start time.
        await Task.WhenAll(
            _sqlContainer.StartAsync(),
            _mongoContainer.StartAsync(),
            _redisContainer.StartAsync());

        var csb = new SqlConnectionStringBuilder(_sqlContainer.GetConnectionString())
        {
            InitialCatalog = "PayFlowTests"
        };
        _sqlConnectionString = csb.ConnectionString;
        _mongoConnectionString = _mongoContainer.GetConnectionString();
        _redisConnectionString = _redisContainer.GetConnectionString();

        // Trigger host build and apply EF Core migrations once for the test collection.
        using var scope = Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<PayFlowDbContext>();
        await dbContext.Database.MigrateAsync();
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await Task.WhenAll(
            _sqlContainer.DisposeAsync().AsTask(),
            _mongoContainer.DisposeAsync().AsTask(),
            _redisContainer.DisposeAsync().AsTask());
    }
}

[CollectionDefinition(Name)]
public sealed class PayFlowIntegrationCollection : ICollectionFixture<PayFlowWebApplicationFactory>
{
    public const string Name = "PayFlowIntegration";
}
