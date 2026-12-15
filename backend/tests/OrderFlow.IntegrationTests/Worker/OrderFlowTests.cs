using OrderFlow.IntegrationTests.Messaging;
using OrderFlow.IntegrationTests.Orders;

namespace OrderFlow.IntegrationTests.Worker;

/// <summary>From the order created in the API to its completion by the worker.</summary>
public sealed class OrderFlowTests(PostgresServer postgres, RabbitMqServer broker)
{
    [Fact]
    public async Task Order_is_processed_for_five_seconds_without_an_open_transaction()
    {
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        await environment.StartWorkerAsync(realTime: true);

        var orderId = await environment.CreateOrderAsync();

        await environment.WaitForStatusAsync(orderId, "Processing");
        (await environment.CountAsync("orders.inbox_messages")).Should().Be(0);
        // The relay keeps using the database, but only for an instant at a time. A transaction opened with
        // the processing would be older than one second by the time the order has been in it for two.
        await Eventually.TrueAsync(
            async () => (bool)(await environment.ScalarAsync(
                "SELECT now() - max(occurred_at) > interval '2 s' FROM orders.order_status_history"))!,
            "time passes");
        (await environment.CountAsync(
            "pg_stat_activity",
            "datname = current_database() AND pid <> pg_backend_pid() AND xact_start < now() - interval '1 s'"))
            .Should().Be(0);
        (await environment.GetHistoryAsync(orderId)).Should().HaveCount(2, "the order is still in the wait");

        await environment.AssertProcessedOnceAsync(orderId);
        var history = await environment.GetHistoryAsync(orderId);
        (history[2].OccurredAt - history[1].OccurredAt).Should()
            .BeGreaterThanOrEqualTo(TimeSpan.FromSeconds(5)).And.BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(2, 2)]
    public async Task Orders_are_processed_at_the_same_time(int workers, int concurrency)
    {
        // With two workers, neither could process the four orders alone.
        const int Orders = 4;
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        for (var i = 0; i < workers; i++)
        {
            await environment.StartWorkerAsync(realTime: true, concurrency: concurrency);
        }

        var ids = await Task.WhenAll(Enumerable.Range(0, Orders).Select(_ => environment.CreateOrderAsync()));

        foreach (var id in ids)
        {
            await environment.AssertProcessedOnceAsync(id);
        }

        var histories = await Task.WhenAll(ids.Select(environment.GetHistoryAsync));
        histories.Max(history => history[1].OccurredAt).Should()
            .BeBefore(histories.Min(history => history[2].OccurredAt), "all must have been in Processing together");
    }

    [Fact]
    public async Task Repeated_message_has_no_further_effect()
    {
        // The original and the copies fit in the two workers only if both take part.
        const int Copies = 10;
        const int Concurrency = 6;
        await using var environment = await ProcessingEnvironment.StartAsync(postgres, broker);
        var received = 0;
        var handled = 0;
        var allReceived = new TaskCompletionSource();
        for (var i = 0; i < 2; i++)
        {
            await environment.StartWorkerAsync(
                concurrency: Concurrency,
                replaceServices: InterceptedHandler.Replace(async (real, message, cancellationToken) =>
                {
                    if (Interlocked.Increment(ref received) == Copies + 1)
                    {
                        allReceived.SetResult();
                    }

                    // All of them start together.
                    await allReceived.Task.WaitAsync(cancellationToken);
                    await real.HandleAsync(message, cancellationToken);
                    Interlocked.Increment(ref handled);
                }));
        }

        var orderId = await environment.CreateOrderAsync();
        var messageId = await environment.GetMessageIdAsync(orderId);
        var body = ProcessingEnvironment.CreateBody(messageId, orderId);
        for (var i = 0; i < Copies; i++)
        {
            await environment.PublishAsync(body);
        }

        await Eventually.TrueAsync(
            () => Task.FromResult(Volatile.Read(ref handled) == Copies + 1), "every copy must be handled");
        await environment.AssertProcessedOnceAsync(orderId);

        // And after the completion.
        await environment.PublishAsync(body);
        await Eventually.TrueAsync(
            () => Task.FromResult(Volatile.Read(ref handled) == Copies + 2), "the late copy must be handled");
        await environment.AssertProcessedOnceAsync(orderId);
        received.Should().Be(Copies + 2, "no copy may count as a failure and be retried");
        (await environment.CountAsync("orders.inbox_messages")).Should().Be(1);
    }
}
