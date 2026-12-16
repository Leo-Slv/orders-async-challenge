using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OrderFlow.Api.Cors;
using OrderFlow.Api.Errors;
using OrderFlow.Api.Health;
using OrderFlow.Api.Modules.Assistant.Infrastructure;
using OrderFlow.Api.Modules.Assistant.Presentation;
using OrderFlow.Api.Modules.Auth.Infrastructure;
using OrderFlow.Api.Modules.Auth.Presentation;
using OrderFlow.Api.Modules.Orders.Presentation;
using OrderFlow.Api.Modules.Orders.Presentation.Realtime;
using OrderFlow.Api.Tracing;
using OrderFlow.Core.Modules.Assistant;
using OrderFlow.Core.Modules.Auth;
using OrderFlow.Core.Modules.Messaging;
using OrderFlow.Core.Modules.Orders;
using OrderFlow.Core.Shared.Postgres;
using OrderFlow.Core.Shared.Tracing;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOrdersModule(builder.Configuration);
builder.Services.AddMessagingModule(builder.Configuration);
builder.Services.AddOrderRealtime();
builder.Services.AddAssistantModule();
builder.Services.AddOpenAiLanguageModel(builder.Configuration);
builder.Services.AddQuestionLimit();
builder.Services.AddAuthModule(builder.Configuration);
builder.Services.AddTokenAuthentication(builder.Configuration);
builder.Services.AddSingleton(provider => new RefreshCookie(provider.GetRequiredService<WebOrigin>()));
builder.Services.AddTracing(
    builder.Configuration,
    "orderflow-api",
    tracing => tracing.AddHttpInstrumentation().AddMessagingInstrumentation());
builder.Services.AddHealthChecks()
    .AddPostgresHealthCheck()
    // Without the broker the API can still accept and read orders.
    .AddRabbitMqHealthCheck(HealthStatus.Degraded)
    .AddNotificationConsumerHealthCheck();
builder.Services.AddWebOriginCors(builder.Configuration);
builder.Services.AddErrorHandling();
// The controllers read the first options; the OpenAPI document and UseErrorHandling read the second.
builder.Services.AddControllers().AddJsonOptions(options => ConfigureJson(options.JsonSerializerOptions));
builder.Services.ConfigureHttpJsonOptions(options => ConfigureJson(options.SerializerOptions));
builder.Services.AddOpenApi(options => options
    .AddCreateOrderRequest()
    .AddAskQuestionRequest()
    .AddAuthRequests()
    .AddBearerSecurity());

var app = builder.Build();

// Before the error handling: without the CORS headers, the browser hides the error from the page.
app.UseCors();
app.UseErrorHandling();
app.UseWebOriginCheck(OrderRealtime.Path);
app.UseWebOriginCheck(AuthController.RefreshPath);
app.UseWebOriginCheck(AuthController.LogoutPath);
app.UseAuthentication();
app.UseAuthorization();
// After the authorization, so that a refused question does not count.
app.UseRateLimiter();

// Every controller is protected, unless it says otherwise.
app.MapControllers().RequireAuthorization();
app.MapOrderRealtime();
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

static void ConfigureJson(JsonSerializerOptions options)
{
    // The default also accepts numbers between quotes, and the OpenAPI document would say so.
    options.NumberHandling = JsonNumberHandling.Strict;
    options.Converters.Add(new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false));
}
