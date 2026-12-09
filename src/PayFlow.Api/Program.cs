using PayFlow.Api.Endpoints;
using PayFlow.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapHealthChecks("/health");
app.MapWebhookEndpoints();

app.Run();

// Expose Program class for WebApplicationFactory<Program> in PayFlow.IntegrationTests
public partial class Program { }
