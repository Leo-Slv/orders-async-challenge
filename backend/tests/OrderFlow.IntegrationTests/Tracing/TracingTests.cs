using System.Diagnostics;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrderFlow.IntegrationTests.Assistant;
using OrderFlow.IntegrationTests.Messaging;
using OrderFlow.IntegrationTests.Orders;
using OrderFlow.IntegrationTests.Realtime;
using OrderFlow.IntegrationTests.Worker;
using RabbitMQ.Client;

namespace OrderFlow.IntegrationTests.Tracing;

/// <summary>Runs alone: the sources of the spans are global, so the other tests would be traced too.</summary>
[CollectionDefinition(nameof(TracingTests), DisableParallelization = true)]
public sealed class TracingCollection;

/// <summary>The exporter points to a port where nobody answers, so these tests also prove that it gets in nobody's way.</summary>
[Collection(nameof(TracingTests))]
public sealed class TracingTests(PostgresServer postgres, RabbitMqServer broker)
{
    private const string Created = "orders.order-created";
    private const string Changed = "orders.order-status-changed";

    private readonly SpanRecorder _recorder = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Order_has_one_trace_from_the_request_to_the_notifications()
    {
        await using var environment = await StartAsync();
        await StartWorkerAsync(environment);

        var orderId = await environment.CreateOrderAsync();

        var trace = await WaitForTraceAsync(environment, orderId);
        var request = trace.Single(span => span.Kind == ActivityKind.Server);
        request.DisplayName.Should().Be("POST orders");
        AssertConnected(trace, request);

        var processing = Deliveries(trace, Created).Should().ContainSingle().Subject;
        PathTo(processing, trace).Should().Equal("publish", "relay OrderCreated", "POST orders");
        foreach (var notification in Deliveries(trace, Changed))
        {
            PathTo(notification, trace).Should().Equal(
                "publish", "relay OrderStatusChanged", "deliver", "publish", "relay OrderCreated", "POST orders");
        }

        var commands = trace.Where(span => span.Source.Name == "Npgsql").ToList();
        commands.Should().Contain(command => command.ParentSpanId == request.SpanId);
        commands.Should().Contain(command => command.ParentSpanId == processing.SpanId);
        trace.Should().OnlyContain(span => span.Status != ActivityStatusCode.Error);
        AssertNothingSensitive(trace);
    }

    [Fact]
    public async Task Order_created_without_the_broker_keeps_the_trace_of_its_request()
    {
        await using var environment = await StartAsync();
        var worker = await StartWorkerAsync(environment);
        worker.Proxy.Cut();
        await Eventually.TrueAsync(async () => !await worker.IsReadyAsync(), "the worker must notice the cut");

        var orderId = await environment.CreateOrderAsync();
        (await environment.GetHistoryAsync(orderId)).Should().ContainSingle();
        worker.Proxy.Restore();

        var trace = await WaitForTraceAsync(environment, orderId);
        AssertConnected(trace, trace.Single(span => span.Kind == ActivityKind.Server));
    }

    [Fact]
    public async Task Every_attempt_is_in_the_same_trace_and_the_one_that_failed_is_marked()
    {
        await using var environment = await StartAsync();
        var attempts = 0;
        await StartWorkerAsync(environment, InterceptedHandler.Replace((real, message, cancellationToken) =>
            Interlocked.Increment(ref attempts) == 1
                ? throw new InvalidOperationException("internal detail")
                : real.HandleAsync(message, cancellationToken)));

        var orderId = await environment.CreateOrderAsync();

        var trace = await WaitForTraceAsync(environment, orderId);
        AssertConnected(trace, trace.Single(span => span.Kind == ActivityKind.Server));
        // The retry returns through the queue, so its span has another name.
        var deliveries = trace
            .Where(span => span.Kind == ActivityKind.Consumer && !IsDeliveryOf(span, Changed))
            .ToList();
        deliveries.Select(span => (span.Status, span.GetTagItem("error.type"))).Should().Equal(
            (ActivityStatusCode.Error, "System.InvalidOperationException"),
            (ActivityStatusCode.Unset, null));
        AssertNothingSensitive(trace);
    }

    [Fact]
    public async Task Message_stored_before_the_trace_context_existed_is_published()
    {
        await using var environment = await StartAsync();
        var orderId = await environment.CreateOrderAsync();
        await using (var context = PostgresServer.CreateContext(environment.ConnectionString))
        {
            await context.Database.MigrateAsync("AddMessageDelivery", Cancellation);
            await context.Database.MigrateAsync(Cancellation);
        }

        (await environment.CountAsync("orders.outbox_messages", "trace_parent IS NULL")).Should().Be(1);
        await StartWorkerAsync(environment);

        await environment.AssertProcessedOnceAsync(orderId);
    }

    [Fact]
    public async Task Question_to_the_assistant_is_traced_without_its_contents()
    {
        await using var openAi = await FakeOpenAi.StartAsync();
        openAi.Calls = [("count_orders_by_status", "{}")];
        await using var api = await OrdersApi.StartAsync(
            postgres,
            _recorder.AddTo,
            ("OTEL_EXPORTER_OTLP_ENDPOINT", "http://127.0.0.1:1"),
            ("Assistant:ApiKey", "sk-marked-key"),
            ("Assistant:Endpoint", openAi.Endpoint));

        using var response = await api.Client.PostAsync(
            "/assistant/questions",
            new StringContent("""{"question":"marked question"}""", Encoding.UTF8, "application/json"),
            Cancellation);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await Eventually.TrueAsync(
            () => Task.FromResult(_recorder.Spans.Any(span => span.Kind == ActivityKind.Server)),
            "the request must be traced");
        _recorder.Spans.Should().Contain(span => span.Source.Name == "Npgsql");
        _recorder.Spans.SelectMany(TextsOf).Should().AllSatisfy(text =>
            text.Should().NotContainAny("marked", FakeOpenAi.Answer));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not a context")]
    [InlineData("00-00000000000000000000000000000000-0000000000000000-01")]
    public async Task Message_without_a_valid_context_is_processed(string? traceParent)
    {
        await using var environment = await StartAsync();
        var orderId = await environment.CreateOrderAsync();
        // Published by the test, instead of the relay.
        await environment.ScalarAsync("UPDATE orders.outbox_messages SET published_at = now()");
        await StartWorkerAsync(environment);

        await environment.PublishAsync(
            ProcessingEnvironment.CreateBody(await environment.GetMessageIdAsync(orderId), orderId),
            new BasicProperties
            {
                Headers = traceParent is null
                    ? null
                    : new Dictionary<string, object?> { ["traceparent"] = Encoding.UTF8.GetBytes(traceParent) },
            });

        await environment.AssertProcessedOnceAsync(orderId);
    }

    [Theory]
    [InlineData("traceparent", true)]
    [InlineData("traceparent", false)]
    [InlineData("Request-Id", true)]
    [InlineData("Request-Id", false)]
    public async Task Request_with_an_invalid_context_creates_the_order(string header, bool tracing)
    {
        await using var environment = tracing
            ? await StartAsync()
            : await ProcessingEnvironment.StartAsync(postgres, broker);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/orders")
        {
            Content = new StringContent(
                """{"customer":"a","product":"b","amount":1}""", Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation(header, "|" + new string('a', 200) + ".");

        using var response = await environment.Client.SendAsync(request, Cancellation);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await environment.CountAsync(
            "orders.outbox_messages",
            "trace_parent IS NULL OR trace_parent ~ '^00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$'")).Should().Be(1, "only a valid context is stored");
    }

    [Fact]
    public async Task Health_checks_the_hub_and_an_idle_worker_leave_no_trace()
    {
        await using var environment = await StartAsync();
        var worker = await StartWorkerAsync(environment);
        await using (var hub = await HubClient.ConnectAsync(environment.Client))
        {
            await environment.Client.GetStringAsync("/health/live", Cancellation);
            await environment.Client.GetStringAsync("/health/ready", Cancellation);
            (await worker.IsReadyAsync()).Should().BeTrue();
            // Not a wait for something to happen: many searches of the relay, which repeat every 50 ms.
            await Task.Delay(TimeSpan.FromSeconds(1), Cancellation);
            await hub.Connection.StopAsync(Cancellation);
        }

        // Proves that the recorder works, and that what came before would have been recorded by now.
        await environment.Client.GetStringAsync("/orders", Cancellation);
        await Eventually.TrueAsync(
            () => Task.FromResult(_recorder.Spans.Any(span => span.Kind == ActivityKind.Server)),
            "the request must be traced");

        _recorder.Spans.Select(span => span.TraceId).Distinct().Should().ContainSingle();
    }

    private async Task<ProcessingEnvironment> StartAsync()
    {
        var environment = await ProcessingEnvironment.CreateWithoutApiAsync(postgres, broker);
        environment.TracingEndpoint = "http://127.0.0.1:1";
        environment.StartApi(_recorder.AddTo);

        return environment;
    }

    private Task<WorkerNode> StartWorkerAsync(
        ProcessingEnvironment environment,
        Action<IServiceCollection>? replaceServices = null) =>
        environment.StartWorkerAsync(replaceServices: services =>
        {
            _recorder.AddTo(services);
            replaceServices?.Invoke(services);
        });

    /// <summary>Waits until the order is completed and the API has handled both notifications.</summary>
    private async Task<IReadOnlyList<Activity>> WaitForTraceAsync(ProcessingEnvironment environment, Guid orderId)
    {
        await environment.AssertProcessedOnceAsync(orderId);
        await Eventually.TrueAsync(
            () => Task.FromResult(Deliveries(_recorder.TraceOf(orderId), Changed).Count == 2),
            "both notifications must be in the trace");

        return _recorder.TraceOf(orderId);
    }

    private static List<Activity> Deliveries(IEnumerable<Activity> trace, string routingKey) =>
        [.. trace.Where(span => IsDeliveryOf(span, routingKey))];

    private static bool IsDeliveryOf(Activity span, string routingKey) =>
        span.Kind == ActivityKind.Consumer
        && Equals(span.GetTagItem("messaging.rabbitmq.destination.routing_key"), routingKey);

    private static void AssertConnected(IReadOnlyList<Activity> trace, Activity root)
    {
        var ids = trace.Select(span => span.SpanId).ToHashSet();

        trace.Where(span => !ids.Contains(span.ParentSpanId)).Should().Equal(root);
    }

    /// <summary>What led to the span, from its parent to the request.</summary>
    private static IEnumerable<string> PathTo(Activity span, IReadOnlyList<Activity> trace)
    {
        while (trace.SingleOrDefault(other => other.SpanId == span.ParentSpanId) is { } parent)
        {
            yield return parent.Source.Name.StartsWith("RabbitMQ", StringComparison.Ordinal)
                ? (string)parent.GetTagItem("messaging.operation.name")!
                : parent.DisplayName;
            span = parent;
        }
    }

    private static IEnumerable<string> TextsOf(Activity span) => span.TagObjects
        .Concat(span.Events.SelectMany(item => item.Tags))
        .Select(tag => $"{tag.Key}={tag.Value}")
        .Append(span.DisplayName)
        .Append(span.StatusDescription ?? "");

    private static void AssertNothingSensitive(IEnumerable<Activity> trace)
    {
        foreach (var span in trace)
        {
            foreach (var text in TextsOf(span))
            {
                text.Should().NotContainAny("Maria", "Silva", "Teclado", "199.9", WorkerFactory.Password, "internal detail");
            }
        }
    }
}
