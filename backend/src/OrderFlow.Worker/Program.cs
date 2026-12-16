using Microsoft.Extensions.Diagnostics.HealthChecks;
using OrderFlow.Core.Modules.Messaging;
using OrderFlow.Core.Modules.Orders;
using OrderFlow.Core.Modules.Orders.Contracts.IntegrationEvents;
using OrderFlow.Core.Shared.Postgres;
using OrderFlow.Core.Shared.Tracing;
using OrderFlow.Worker;
using OrderFlow.Worker.Health;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOrdersModule(builder.Configuration);
builder.Services.AddMessagingModule(builder.Configuration);
builder.Services.AddOutboxRelay();
builder.Services.AddMessageConsumer(builder.Configuration);
builder.Services.AddMessageHandler<OrderCreatedHandler>(OrderCreated.EventName);
builder.Services.AddTracing(
    builder.Configuration, "orderflow-worker", tracing => tracing.AddMessagingInstrumentation());
builder.Services.AddHealthChecks()
    .AddPostgresHealthCheck()
    // Without the broker there is no work to do.
    .AddRabbitMqHealthCheck(HealthStatus.Unhealthy)
    .AddMessageConsumerHealthCheck()
    .AddOutboxRelayHealthCheck();

var app = builder.Build();

app.MapHealthEndpoints();

app.Run();
