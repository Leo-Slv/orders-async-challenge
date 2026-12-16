using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace OrderFlow.IntegrationTests.Assistant;

/// <summary>Takes the place of the service over real HTTP, and keeps what it receives.</summary>
internal sealed class FakeOpenAi : IAsyncDisposable
{
    public const string Answer = "Resposta escrita pelo modelo.";

    private readonly WebApplication _app;
    private readonly ConcurrentQueue<JsonNode> _requests = new();

    private FakeOpenAi()
    {
        Respond = WorkAsync;
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        _app = builder.Build();
        _app.MapPost("/v1/responses", async (HttpContext context) =>
        {
            Authorization = context.Request.Headers.Authorization;
            var request = (await JsonNode.ParseAsync(context.Request.Body))!;
            _requests.Enqueue(request);
            await Respond(context, request);
        });
    }

    public string Endpoint { get; private set; } = "";

    public IReadOnlyList<JsonNode> Requests => [.. _requests];

    public string? Authorization { get; private set; }

    /// <summary>The queries that the model asks for, when the API lets it.</summary>
    public (string Name, string Arguments)[] Calls { get; set; } = [];

    /// <summary>Replaces the response of a service that works.</summary>
    public Func<HttpContext, JsonNode, Task> Respond { get; set; }

    public static async Task<FakeOpenAi> StartAsync()
    {
        var server = new FakeOpenAi();
        await server._app.StartAsync(TestContext.Current.CancellationToken);
        server.Endpoint = $"{server._app.Urls.Single()}/v1";

        return server;
    }

    public static Task WriteAsync(HttpContext context, string status, params JsonNode[] output) =>
        context.Response.WriteAsJsonAsync(new JsonObject
        {
            ["id"] = "resp_1",
            ["object"] = "response",
            ["created_at"] = 1_790_000_000,
            ["status"] = status,
            ["model"] = "gpt-5.4-mini",
            ["parallel_tool_calls"] = true,
            ["tool_choice"] = "auto",
            ["tools"] = new JsonArray(),
            ["output"] = new JsonArray(output),
        });

    public static Task RefuseAsync(HttpContext context, int status, string code, string message)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new { error = new { message, type = "error", code } });
    }

    public Task WorkAsync(HttpContext context, JsonNode request)
    {
        var mayCall = request["tool_choice"]!.GetValue<string>() == "auto" && Calls.Length > 0;

        return WriteAsync(context, "completed", mayCall ? [.. Calls.Select(FunctionCall)] : [Message(Answer)]);
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private static JsonNode FunctionCall((string Name, string Arguments) call, int index) => new JsonObject
    {
        ["type"] = "function_call",
        ["id"] = $"fc_{index}",
        ["call_id"] = $"call_{index}",
        ["name"] = call.Name,
        ["arguments"] = call.Arguments,
        ["status"] = "completed",
    };

    private static JsonObject Message(string text) => new()
    {
        ["type"] = "message",
        ["id"] = "msg_1",
        ["role"] = "assistant",
        ["status"] = "completed",
        ["content"] = new JsonArray(new JsonObject
        {
            ["type"] = "output_text",
            ["text"] = text,
            ["annotations"] = new JsonArray(),
        }),
    };
}
