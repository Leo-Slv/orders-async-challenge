using System.Diagnostics;
using System.Text;
using OrderFlow.IntegrationTests.Messaging;
using OrderFlow.IntegrationTests.Orders;
using Testcontainers.RabbitMq;

namespace OrderFlow.IntegrationTests.Worker;

/// <summary>The order is completed, once, whatever happens to the worker or to the broker.</summary>
public sealed class RecoveryTests(PostgresServer postgres, RabbitMqServer broker)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Another_worker_finishes_the_order_of_one_that_went_down()
    {
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        var lost = await environment.StartWorkerAsync(realTime: true);
        var other = await environment.StartWorkerAsync(realTime: true, waitUntilReady: false);
        other.Proxy.Cut();
        await Eventually.TrueAsync(async () => !await other.IsReadyAsync(), "only one worker may take the order");
        var orderId = await environment.CreateOrderAsync();
        await environment.WaitForStatusAsync(orderId, "Processing");

        // Without the database, the lost worker cannot complete the order even if it keeps running.
        lost.CutOff();
        (await environment.GetHistoryAsync(orderId)).Should().HaveCount(2);
        other.Proxy.Restore();

        (await environment.CountAsync("orders.inbox_messages")).Should().Be(0);
        await environment.AssertProcessedOnceAsync(orderId);
        await AssertWaitedAtLeastFiveSecondsAsync(environment, orderId);
    }

    [Fact]
    public async Task Worker_resumes_the_order_after_losing_the_connection()
    {
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        var deliveries = 0;
        var worker = await environment.StartWorkerAsync(
            realTime: true,
            replaceServices: InterceptedHandler.Replace((real, message, cancellationToken) =>
            {
                Interlocked.Increment(ref deliveries);
                return real.HandleAsync(message, cancellationToken);
            }));
        var orderId = await environment.CreateOrderAsync();
        await environment.WaitForStatusAsync(orderId, "Processing");

        worker.Proxy.DropConnections();

        (await environment.CountAsync("orders.inbox_messages")).Should().Be(0);
        await environment.AssertProcessedOnceAsync(orderId);
        deliveries.Should().Be(2);
        await AssertWaitedAtLeastFiveSecondsAsync(environment, orderId);
    }

    [Fact]
    public async Task Worker_that_stops_returns_the_order_to_the_queue()
    {
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        var stopped = await environment.StartWorkerAsync(realTime: true);
        var orderId = await environment.CreateOrderAsync();
        await environment.WaitForStatusAsync(orderId, "Processing");

        var stopping = Stopwatch.StartNew();
        await stopped.DisposeAsync();

        // Docker kills the process after 10 seconds.
        stopping.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(8));
        (await environment.CountAsync("orders.inbox_messages")).Should().Be(0);
        var returned = await environment.TakeAsync(ProcessingEnvironment.ProcessingQueue);
        returned.Should().NotBeNull("the message must be back as soon as the worker stops");
        returned.BasicProperties.Headers.Should().NotContainKey("orderflow-attempt", "it is not a failure");

        await environment.PublishAsync(Encoding.UTF8.GetString(returned.Body.Span));
        await environment.StartWorkerAsync(realTime: true);
        await environment.AssertProcessedOnceAsync(orderId);
    }

    [Fact]
    public async Task Crash_after_completing_the_order_and_before_the_acknowledgement_repeats_nothing()
    {
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        var completed = new TaskCompletionSource();
        var deliveries = 0;
        var handled = 0;
        var worker = await environment.StartWorkerAsync(
            replaceServices: InterceptedHandler.Replace(async (real, message, cancellationToken) =>
            {
                var first = Interlocked.Increment(ref deliveries) == 1;
                await real.HandleAsync(message, cancellationToken);
                if (first)
                {
                    // Everything is saved, and the acknowledgement never leaves.
                    completed.SetResult();
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }

                Interlocked.Increment(ref handled);
            }));
        var orderId = await environment.CreateOrderAsync();
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(30), Cancellation);
        var history = await environment.GetHistoryAsync(orderId);
        history.Should().HaveCount(3);

        worker.Proxy.DropConnections();

        await Eventually.TrueAsync(
            () => Task.FromResult(Volatile.Read(ref handled) == 1), "the message must be delivered again");
        deliveries.Should().Be(2);
        await environment.AssertProcessedOnceAsync(orderId);
        (await environment.GetHistoryAsync(orderId)).Should().Equal(history);
    }

    [Fact]
    public async Task Worker_subscribes_again_after_the_queue_is_deleted()
    {
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        await environment.StartWorkerAsync();

        // The connection and the channel stay open: the broker only cancels the consumer.
        await (await environment.GetChannelAsync()).QueueDeleteAsync(
            ProcessingEnvironment.ProcessingQueue, ifUnused: false, ifEmpty: false, cancellationToken: Cancellation);

        await environment.AssertProcessedOnceAsync(await environment.CreateOrderAsync());
    }

    [Fact]
    public async Task Orders_created_without_the_broker_are_processed_when_it_returns()
    {
        var port = FreePort.Find();
        await using var container = new RabbitMqBuilder(TestImages.RabbitMq)
            .WithPortBinding(port, RabbitMqBuilder.RabbitMqPort)
            .WithUsername(WorkerFactory.Username)
            .WithPassword(WorkerFactory.Password)
            .Build();
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, port);

        // The API and the worker start before the broker exists, and neither restarts until the end.
        var worker = await environment.StartWorkerAsync(waitUntilReady: false);
        var first = await environment.CreateOrderAsync();
        await AssertPendingAsync(first);
        await container.StartAsync(Cancellation);
        await environment.AssertProcessedOnceAsync(first);

        await container.StopAsync(Cancellation);
        await Eventually.TrueAsync(async () => !await worker.IsReadyAsync(), "the worker must notice");
        var second = await environment.CreateOrderAsync();
        await AssertPendingAsync(second);
        await container.StartAsync(Cancellation);
        await environment.AssertProcessedOnceAsync(second);

        // Frozen: the connection stays open and nothing answers.
        await container.PauseAsync(Cancellation);
        var third = await environment.CreateOrderAsync();
        (await environment.GetHistoryAsync(third)).Should().ContainSingle();
        await container.UnpauseAsync(Cancellation);
        await environment.AssertProcessedOnceAsync(third);

        async Task AssertPendingAsync(Guid orderId)
        {
            (await environment.GetHistoryAsync(orderId)).Select(change => change.Status).Should().Equal("Pending");
            (await environment.CountAsync(
                "orders.outbox_messages",
                $"correlation_id = '{orderId}' AND published_at IS NULL AND publish_attempts = 0")).Should().Be(1);
        }
    }

    private static async Task AssertWaitedAtLeastFiveSecondsAsync(ProcessingEnvironment environment, Guid orderId)
    {
        var history = await environment.GetHistoryAsync(orderId);

        (history[2].OccurredAt - history[1].OccurredAt).Should().BeGreaterThanOrEqualTo(TimeSpan.FromSeconds(5));
    }
}
