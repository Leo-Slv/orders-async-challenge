using Microsoft.Extensions.Diagnostics.HealthChecks;
using OrderFlow.Api.Health;
using OrderFlow.Core.Modules.Messaging;
using OrderFlow.Core.Modules.Orders;
using OrderFlow.Core.Shared.Postgres;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOrdersModule(builder.Configuration);
builder.Services.AddMessagingModule(builder.Configuration);
builder.Services.AddHealthChecks()
    .AddPostgresHealthCheck()
    // Without the broker the API can still accept and read orders.
    .AddRabbitMqHealthCheck(HealthStatus.Degraded);
builder.Services.AddOpenApi();

var app = builder.Build();

app.MapHealthEndpoints();
app.MapOpenApi();
// Scalar shows its own commercial tools and hosted services by default, some only on localhost.
// They are not part of this project, and its AI chat would pass for the assistant of the application.
app.MapScalarApiReference(options => options
    .HideDeveloperTools()
    .HideClientButton()
    .DisableAgent()
    .DisableTelemetry());

app.Run();
