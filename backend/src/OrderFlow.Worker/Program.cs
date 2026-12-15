using Microsoft.Extensions.Diagnostics.HealthChecks;
using OrderFlow.Core.Modules.Messaging;
using OrderFlow.Core.Modules.Orders;
using OrderFlow.Core.Shared.Postgres;
using OrderFlow.Worker.Health;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOrdersModule(builder.Configuration);
builder.Services.AddMessagingModule(builder.Configuration);
builder.Services.AddHealthChecks()
    .AddPostgresHealthCheck()
    // Without the broker there is no work to do.
    .AddRabbitMqHealthCheck(HealthStatus.Unhealthy);

var app = builder.Build();

app.MapHealthEndpoints();

app.Run();
