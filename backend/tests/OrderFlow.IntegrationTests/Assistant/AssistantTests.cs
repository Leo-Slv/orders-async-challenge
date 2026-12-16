using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrderFlow.Core.Modules.Assistant.Application;
using OrderFlow.IntegrationTests.Orders;

namespace OrderFlow.IntegrationTests.Assistant;

/// <summary>The real API, database and OpenAI client. Only the service at the other end is replaced.</summary>
public sealed class AssistantTests(PostgresServer postgres)
{
    private const string Key = "sk-test-not-a-real-key";
    private const string Question = "Quantos pedidos temos hoje, segundo a pergunta-marcada?";
    private const string Today = """{"period":"Today"}""";

    private static readonly DateTimeOffset Now = new(2026, 12, 16, 15, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions Readable =
        new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly LogRecorder _logs = new();

    public static TheoryData<string, string> Failures => new()
    {
        { "quota", "status 429 and code insufficient_quota" },
        { "server error", "status 500 and code unknown" },
        { "not json", "the request to OpenAI failed" },
        { "incomplete", "status Incomplete" },
        { "no text", "OpenAI returned no text" },
        { "unknown query", "a query that does not exist" },
        { "unreachable", "the request to OpenAI failed" },
    };

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Assistant_answer()
    {
        await using var openAi = await FakeOpenAi.StartAsync();
        await using var api = await StartAsync(openAi);
        await CompleteOrderAsync(api);
        await api.CreateOrderAsync();
        openAi.Calls =
        [
            ("count_created_orders", Today),
            ("count_orders_by_status", "{}"),
            ("get_average_approval_time", """{"period":"ThisMonth"}"""),
            ("get_completed_orders_total", """{"period":"AllTime"}"""),
        ];

        using var response = await AskAsync(api);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await Golden.MatchAsync(await response.Content.ReadAsStringAsync(Cancellation));
    }

    [Fact]
    public async Task Assistant_out_of_scope()
    {
        await using var openAi = await FakeOpenAi.StartAsync();
        await using var api = await StartAsync(openAi);

        using var response = await AskAsync(api);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        openAi.Requests.Should().ContainSingle();
        await Golden.MatchAsync(await response.Content.ReadAsStringAsync(Cancellation));
    }

    [Fact]
    public async Task Without_orders_the_average_is_null()
    {
        await using var openAi = await FakeOpenAi.StartAsync();
        await using var api = await StartAsync(openAi);
        openAi.Calls = [("get_average_approval_time", Today)];

        using var response = await AskAsync(api);

        (await response.Content.ReadAsStringAsync(Cancellation)).Should().Contain(
            """[{"query":"ApprovalTime","period":"Today","count":0,"averageSeconds":null}]""");
    }

    [Fact]
    public async Task OpenAi_receives_only_the_question_the_queries_and_the_totals()
    {
        await using var openAi = await FakeOpenAi.StartAsync();
        await using var api = await StartAsync(openAi);
        await CompleteOrderAsync(api);
        openAi.Calls = [("get_completed_orders_total", Today)];

        using var response = await AskAsync(api);

        openAi.Authorization.Should().Be($"Bearer {Key}");
        openAi.Requests.Should().HaveCount(2);
        foreach (var request in openAi.Requests)
        {
            request["model"]!.GetValue<string>().Should().Be("gpt-5.4-mini");
            request["store"]!.GetValue<bool>().Should().BeFalse();
            request["max_output_tokens"]!.GetValue<int>().Should().Be(500);
            request["reasoning"]!["effort"]!.GetValue<string>().Should().Be("none");
            var tools = request["tools"]!.AsArray();
            tools.Should().HaveCount(4);
            tools.Should().OnlyContain(tool =>
                tool!["type"]!.GetValue<string>() == "function" && tool["strict"]!.GetValue<bool>());

            request.ToJsonString(Readable).Should()
                .Contain("pergunta-marcada").And.NotContain("Maria Silva").And.NotContain("Teclado");
        }

        openAi.Requests[0]["tool_choice"]!.GetValue<string>().Should().Be("auto");
        openAi.Requests[1]["tool_choice"]!.GetValue<string>().Should().Be("none");
        var output = openAi.Requests[1]["input"]!.AsArray()[^1]!;
        output["type"]!.GetValue<string>().Should().Be("function_call_output");
        output["call_id"]!.GetValue<string>().Should().Be("call_0");
        output["output"]!.GetValue<string>().Should().Be(
            "Valor total dos pedidos finalizados hoje: R$ 199,90. Quantidade: 1.");
    }

    [Fact]
    public async Task Key_question_and_answer_do_not_go_to_the_logs()
    {
        await using var openAi = await FakeOpenAi.StartAsync();
        await using var api = await StartAsync(openAi);
        openAi.Calls = [("count_orders_by_status", "{}")];
        using var answered = await AskAsync(api);
        answered.StatusCode.Should().Be(HttpStatusCode.OK);
        // The service quotes part of the key in this message.
        openAi.Respond = (context, _) =>
            FakeOpenAi.RefuseAsync(context, 401, "invalid_api_key", $"Incorrect API key provided: {Key}. {Question}");
        using var refused = await AskAsync(api);

        refused.StatusCode.Should().Be(HttpStatusCode.BadGateway);
        _logs.Text.Should().Contain("status 401 and code invalid_api_key");
        _logs.Text.Should().NotContain(Key).And.NotContain("pergunta-marcada").And.NotContain(FakeOpenAi.Answer);
    }

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Failure_of_the_service_is_reported_without_affecting_the_orders(string failure, string reason)
    {
        await using var openAi = await FakeOpenAi.StartAsync();
        await using var api = await StartAsync(openAi);
        openAi.Calls = [failure == "unknown query" ? ("run_sql", "{}") : ("count_orders_by_status", "{}")];
        openAi.Respond = failure switch
        {
            "quota" => (context, _) =>
                FakeOpenAi.RefuseAsync(context, 429, "insufficient_quota", "You exceeded your current quota."),
            "server error" => (context, _) =>
            {
                context.Response.StatusCode = 500;
                return Task.CompletedTask;
            }
            ,
            "not json" => (context, _) => context.Response.WriteAsync("<html>"),
            "incomplete" => (context, _) => FakeOpenAi.WriteAsync(context, "incomplete"),
            "no text" => (context, request) => request["tool_choice"]!.GetValue<string>() == "none"
                ? FakeOpenAi.WriteAsync(context, "completed")
                : openAi.WorkAsync(context, request),
            _ => openAi.WorkAsync,
        };
        if (failure == "unreachable")
        {
            await openAi.DisposeAsync();
        }

        using var response = await AskAsync(api);

        await AssertProblemAsync(
            response,
            502,
            """{"title":"O assistente não conseguiu responder.","status":502,"code":"assistant_failed"}""");
        _logs.Text.Should().Contain(reason);
        await api.CreateOrderAsync();
        // Degraded only because these tests have no broker.
        using var health = await api.Client.GetAsync("/health/ready", Cancellation);
        health.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Temporary_failure_is_tried_once_more()
    {
        await using var openAi = await FakeOpenAi.StartAsync();
        await using var api = await StartAsync(openAi);
        openAi.Calls = [("count_orders_by_status", "{}")];
        openAi.Respond = (context, request) => openAi.Requests.Count == 1
            ? FakeOpenAi.RefuseAsync(context, 503, "overloaded", "Try again.")
            : openAi.WorkAsync(context, request);

        using var response = await AskAsync(api);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        openAi.Requests.Should().HaveCount(3);
    }

    [Fact]
    public async Task Slow_service_is_abandoned()
    {
        await using var openAi = await FakeOpenAi.StartAsync();
        await using var api = await StartAsync(
            openAi, services => services.AddSingleton(new AssistantSettings(TimeSpan.FromMilliseconds(300))));
        // Ends when the API gives up and closes the connection.
        openAi.Respond = (context, _) => Task.Delay(Timeout.Infinite, context.RequestAborted)
            .ContinueWith(_ => { }, TaskScheduler.Default);

        using var response = await AskAsync(api);

        await AssertProblemAsync(
            response,
            504,
            """{"title":"O assistente demorou demais para responder.","status":504,"code":"assistant_timeout"}""");
    }

    [Theory]
    [InlineData("{}", "Informe a pergunta como texto.")]
    [InlineData("""{"question":1}""", "Informe a pergunta como texto.")]
    [InlineData("""{"question":"  "}""", "A pergunta não pode ficar em branco.")]
    public async Task Invalid_question(string body, string error)
    {
        await using var openAi = await FakeOpenAi.StartAsync();
        await using var api = await StartAsync(openAi);

        using var response = await PostAsync(api, body);

        await AssertProblemAsync(
            response,
            400,
            """{"title":"Dados inválidos.","status":400,"code":"validation_error","errors":{"question":["""
            + $"\"{error}\"" + "]}}");
        openAi.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Questions_beyond_the_limit_are_refused()
    {
        await using var openAi = await FakeOpenAi.StartAsync();
        await using var api = await StartAsync(openAi);
        // The minute starts with the first question, so it does not turn during the test.
        for (var i = 0; i < 10; i++)
        {
            using var accepted = await AskAsync(api);
            accepted.StatusCode.Should().Be(HttpStatusCode.OK);
        }

        using var refused = await AskAsync(api);

        await AssertProblemAsync(
            refused,
            429,
            """{"title":"Muitas perguntas em pouco tempo.","status":429,"code":"assistant_rate_limited"}""");
        // The limit is only for the questions.
        (await api.Client.GetStringAsync("/assistant", Cancellation)).Should().Be("""{"available":true}""");
        await api.CreateOrderAsync();
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Without_a_key_only_the_assistant_is_turned_off(string key)
    {
        await using var api = await OrdersApi.StartAsync(postgres, null, ("Assistant:ApiKey", key));

        (await api.Client.GetStringAsync("/assistant", Cancellation)).Should().Be("""{"available":false}""");
        using var response = await AskAsync(api);

        await AssertProblemAsync(
            response,
            503,
            """{"title":"O assistente está desativado.","status":503,"code":"assistant_unavailable"}""");
        await api.CreateOrderAsync();
    }

    private Task<OrdersApi> StartAsync(FakeOpenAi openAi, Action<IServiceCollection>? replaceServices = null) =>
        OrdersApi.StartAsync(
            postgres,
            services =>
            {
                services.AddSingleton<TimeProvider>(new FixedClock(Now));
                services.AddSingleton<ILoggerProvider>(_logs);
                replaceServices?.Invoke(services);
            },
            ("Assistant:ApiKey", Key),
            ("Assistant:Endpoint", openAi.Endpoint),
            ("Logging:LogLevel:Default", "Trace"));

    private static async Task CompleteOrderAsync(OrdersApi api)
    {
        var id = JsonNode.Parse(await api.CreateOrderAsync())!["id"]!.GetValue<Guid>();
        await api.ProcessOrderAsync(id, Now.AddSeconds(0.2), Now.AddSeconds(5.25));
    }

    private static Task<HttpResponseMessage> AskAsync(OrdersApi api) =>
        PostAsync(api, JsonSerializer.Serialize(new { question = Question }));

    private static Task<HttpResponseMessage> PostAsync(OrdersApi api, string body) => api.Client.PostAsync(
        "/assistant/questions", new StringContent(body, Encoding.UTF8, "application/json"), Cancellation);

    private static async Task AssertProblemAsync(HttpResponseMessage response, int status, string body)
    {
        (await response.Content.ReadAsStringAsync(Cancellation)).Should().Be(body);
        ((int)response.StatusCode).Should().Be(status);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
    }

    private sealed class LogRecorder : ILoggerProvider, ILogger
    {
        private readonly ConcurrentQueue<string> _entries = new();

        public string Text => string.Join('\n', _entries);

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            _entries.Enqueue($"{formatter(state, exception)} {exception}");

        public void Dispose()
        {
        }
    }
}
