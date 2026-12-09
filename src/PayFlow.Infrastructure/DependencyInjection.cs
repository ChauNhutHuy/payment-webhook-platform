using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;
using PayFlow.Application.Abstractions;
using PayFlow.Application.UseCases.ProcessBankTransaction;
using PayFlow.Infrastructure.Caching;
using PayFlow.Infrastructure.Persistence;
using StackExchange.Redis;

namespace PayFlow.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("SqlServer")
            ?? "Server=localhost,1433;Database=PayFlow;User Id=sa;Password=Your_password123!;TrustServerCertificate=True;";

        services.AddDbContext<PayFlowDbContext>(options =>
            options.UseSqlServer(connectionString));

        services.AddScoped<IOrderRepository, EfOrderRepository>();
        services.AddScoped<IBankTransactionRepository, EfBankTransactionRepository>();
        services.AddScoped<ProcessBankTransactionHandler>();

        var mongoConnectionString = configuration.GetConnectionString("MongoDb");
        if (!string.IsNullOrWhiteSpace(mongoConnectionString))
        {
            var mongoDatabaseName = configuration["MongoDb:DatabaseName"] ?? "payflow";
            services.AddSingleton<IMongoClient>(_ => new MongoClient(mongoConnectionString));
            services.AddSingleton(sp => sp.GetRequiredService<IMongoClient>().GetDatabase(mongoDatabaseName));
            services.AddScoped<IRawWebhookStore, MongoRawWebhookStore>();
        }
        else
        {
            services.AddScoped<IRawWebhookStore, NoOpRawWebhookStore>();
        }

        var redisConnectionString = configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redisConnectionString))
        {
            services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisConnectionString));
            services.AddScoped<IWebhookMarkerStore, RedisWebhookMarkerStore>();
        }
        else
        {
            services.AddScoped<IWebhookMarkerStore, NoOpWebhookMarkerStore>();
        }

        return services;
    }
}
