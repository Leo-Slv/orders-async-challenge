using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OrderFlow.Core.Modules.Orders.Application;
using OrderFlow.Core.Modules.Orders.Application.Abstractions;

namespace OrderFlow.IntegrationTests.Orders;

/// <summary>Each execution of a use case has its own scope, as each step of a delivery will have.</summary>
public sealed class OrderProcessingTests(PostgresServer postgres)
{
    private static readonly Guid MessageId = Guid.Parse("0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c48");
    private static readonly DateTimeOffset Start = new(2026, 12, 15, 13, 45, 30, TimeSpan.Zero);

    private static readonly StoredState Pending = new("Pending", Version: 1, "Pending", Inbox: 0, "OrderCreated");
    private static readonly StoredState Processing =
        new("Processing", Version: 2, "Pending,Processing", Inbox: 0, "OrderCreated,Processing 2");
    private static readonly StoredState Completed =
        new("Completed", Version: 3, "Pending,Processing,Completed", Inbox: 1, "OrderCreated,Processing 2,Completed 3");

    // Reached without the use cases, so there are no events of the changes.
    private static readonly StoredState CompletedWithoutEvents = Completed with { Events = "OrderCreated" };

    private readonly FixedClock _clock = new(Start);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Order_is_started_resumed_and_completed_once()
    {
        await using var api = await StartApiAsync();
        var id = await CreateAsync(api);

        (await StartAsync(api, id)).Should().Be(InProgress(seconds: 5));
        (await ReadStateAsync(api)).Should().Be(Processing);

        _clock.Now = Start.AddSeconds(3);
        (await StartAsync(api, id)).Should().Be(InProgress(seconds: 2));
        (await ReadStateAsync(api)).Should().Be(Processing);

        _clock.Now = Start.AddSeconds(5);
        (await CompleteAsync(api, id)).Should().Be(CompleteOrderProcessingResult.Completed);
        (await ReadStateAsync(api)).Should().Be(Completed);

        (await StartAsync(api, id)).Should().Be(new StartOrderProcessingResult.AlreadyHandled());
        (await CompleteAsync(api, id)).Should().Be(CompleteOrderProcessingResult.AlreadyHandled);
        (await ReadStateAsync(api)).Should().Be(Completed);
    }

    [Fact]
    public async Task Completed_order_without_the_message_only_receives_the_record()
    {
        await using var api = await StartApiAsync();
        var id = await CreateAsync(api);
        await api.ProcessOrderAsync(id, Start, Start.AddSeconds(5));
        (await ReadStateAsync(api)).Should().Be(CompletedWithoutEvents with { Inbox = 0 });

        (await StartAsync(api, id)).Should().Be(InProgress(seconds: 0));
        (await CompleteAsync(api, id)).Should().Be(CompleteOrderProcessingResult.Completed);

        (await ReadStateAsync(api)).Should().Be(CompletedWithoutEvents);
    }

    [Fact]
    public async Task Missing_order_leaves_no_record()
    {
        await using var api = await StartApiAsync();
        await CreateAsync(api);

        (await StartAsync(api, Guid.NewGuid())).Should().Be(new StartOrderProcessingResult.OrderNotFound());
        (await CompleteAsync(api, Guid.NewGuid())).Should().Be(CompleteOrderProcessingResult.OrderNotFound);

        (await ReadStateAsync(api)).Should().Be(Pending);
    }

    [Fact]
    public async Task Start_that_loses_the_race_is_a_conflict_without_effects()
    {
        await using var api = await StartApiAsync();
        var id = await CreateAsync(api);

        var lose = () => StartAsync(api, id, beforeSaving: () => StartAsync(api, id));

        await lose.Should().ThrowAsync<ConcurrencyConflictException>();
        (await ReadStateAsync(api)).Should().Be(Processing);
        (await StartAsync(api, id)).Should().Be(InProgress(seconds: 5));
    }

    [Fact]
    public async Task Completion_that_loses_the_race_is_a_conflict_without_effects()
    {
        await using var api = await StartApiAsync();
        var id = await CreateAsync(api);
        await StartAsync(api, id);

        var lose = () => CompleteAsync(api, id, beforeSaving: () => CompleteAsync(api, id));

        await lose.Should().ThrowAsync<ConcurrencyConflictException>();
        (await ReadStateAsync(api)).Should().Be(Completed);
        (await CompleteAsync(api, id)).Should().Be(CompleteOrderProcessingResult.AlreadyHandled);
    }

    [Fact]
    public async Task Record_that_loses_the_race_is_a_conflict_without_effects()
    {
        await using var api = await StartApiAsync();
        var id = await CreateAsync(api);
        await api.ProcessOrderAsync(id, Start, Start.AddSeconds(5));

        // The order does not change here, so only the key of the inbox can detect the conflict.
        var lose = () => CompleteAsync(api, id, beforeSaving: () => CompleteAsync(api, id));

        (await lose.Should().ThrowAsync<ConcurrencyConflictException>())
            .WithInnerException<DbUpdateException>()
            .WithInnerException<PostgresException>()
            .Which.ConstraintName.Should().Be("pk_inbox_messages");
        (await ReadStateAsync(api)).Should().Be(CompletedWithoutEvents);
    }

    [Fact]
    public async Task Simultaneous_deliveries_store_each_change_and_its_event_once()
    {
        await using var api = await StartApiAsync();
        var id = await CreateAsync(api);

        await RaceAsync(allRead => StartAsync(api, id, allRead));
        (await ReadStateAsync(api)).Should().Be(Processing);

        await RaceAsync(allRead => CompleteAsync(api, id, allRead));
        (await ReadStateAsync(api)).Should().Be(Completed);
    }

    [Fact]
    public async Task Events_have_the_order_and_the_instants_of_its_history()
    {
        await using var api = await StartApiAsync();
        var id = await CreateAsync(api);
        _clock.Now = Start.AddSeconds(1).AddMicroseconds(123_456);
        await StartAsync(api, id);
        _clock.Now = Start.AddSeconds(7);
        await CompleteAsync(api, id);

        // A single query also proves that every event has a change in the history, and the other way round.
        await using var command = api.Database.CreateCommand(
            """
            SELECT count(*), count(DISTINCT message.id)
            FROM orders.outbox_messages message
            JOIN orders.order_status_history change
                ON change.order_id = message.correlation_id
                AND change.order_id = (message.payload ->> 'orderId')::uuid
                AND change.status = message.payload ->> 'status'
                AND change.occurred_at = message.occurred_at
            WHERE message.event_type = 'OrderStatusChanged'
            """);
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        await reader.ReadAsync(Cancellation);

        (reader.GetInt64(0), reader.GetInt64(1)).Should().Be((2, 2));
    }

    [Theory]
    [InlineData("orders")]
    [InlineData("order_status_history")]
    [InlineData("outbox_messages")]
    public async Task Start_is_not_stored_when_one_of_the_tables_refuses_the_row(string table)
    {
        await using var api = await StartApiAsync();
        var id = await CreateAsync(api);
        await api.ExecuteAsync($"ALTER TABLE orders.{table} ADD CONSTRAINT refuse_all CHECK (false) NOT VALID");

        var start = () => StartAsync(api, id);

        (await start.Should().ThrowAsync<DbUpdateException>())
            .WithInnerException<PostgresException>()
            .Which.ConstraintName.Should().Be("refuse_all");
        (await ReadStateAsync(api)).Should().Be(Pending);

        // The same start succeeds without the constraint, so it was the cause of the failure.
        await api.ExecuteAsync($"ALTER TABLE orders.{table} DROP CONSTRAINT refuse_all");
        await start();
        (await ReadStateAsync(api)).Should().Be(Processing);
    }

    [Fact]
    public async Task Change_and_event_are_undone_together_when_the_commit_fails()
    {
        await using var api = await StartApiAsync();
        var id = await CreateAsync(api);
        var start = () => StartAsync(api, id);
        var complete = () => CompleteAsync(api, id);

        await RefuseCommitAsync(api);
        await AssertRefusedAsync(start);
        (await ReadStateAsync(api)).Should().Be(Pending);

        await AcceptCommitAsync(api);
        await start();
        (await ReadStateAsync(api)).Should().Be(Processing);

        await RefuseCommitAsync(api);
        await AssertRefusedAsync(complete);
        (await ReadStateAsync(api)).Should().Be(Processing);

        await AcceptCommitAsync(api);
        await complete();
        (await ReadStateAsync(api)).Should().Be(Completed);

        // The trigger runs on commit, after every row was written. It fails only if the order and its history
        // were written by the same transaction as the event.
        static Task RefuseCommitAsync(OrdersApi api) => api.ExecuteAsync(
            """
            CREATE OR REPLACE FUNCTION refuse_commit() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF EXISTS (SELECT FROM orders.orders
                           WHERE id = NEW.correlation_id AND xmin = pg_current_xact_id()::xid)
                    AND EXISTS (SELECT FROM orders.order_status_history
                                WHERE order_id = NEW.correlation_id AND status = NEW.payload ->> 'status'
                                    AND xmin = pg_current_xact_id()::xid) THEN
                    RAISE EXCEPTION 'refused on commit';
                END IF;
                RETURN NULL;
            END $$;
            CREATE CONSTRAINT TRIGGER refuse_commit AFTER INSERT ON orders.outbox_messages
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION refuse_commit();
            """);

        static Task AcceptCommitAsync(OrdersApi api) =>
            api.ExecuteAsync("DROP TRIGGER refuse_commit ON orders.outbox_messages");

        static async Task AssertRefusedAsync(Func<Task> change) =>
            (await change.Should().ThrowAsync<Exception>())
                .Which.GetBaseException().Should().BeOfType<PostgresException>()
                .Which.MessageText.Should().Be("refused on commit");
    }

    [Theory]
    [InlineData("orders")]
    [InlineData("order_status_history")]
    [InlineData("inbox_messages")]
    [InlineData("outbox_messages")]
    public async Task Completion_is_not_stored_when_one_of_the_tables_refuses_the_row(string table)
    {
        await using var api = await StartApiAsync();
        var id = await CreateAsync(api);
        await StartAsync(api, id);
        await api.ExecuteAsync($"ALTER TABLE orders.{table} ADD CONSTRAINT refuse_all CHECK (false) NOT VALID");

        var complete = () => CompleteAsync(api, id);

        // Also shows that only conflicts are converted.
        (await complete.Should().ThrowAsync<DbUpdateException>())
            .WithInnerException<PostgresException>()
            .Which.ConstraintName.Should().Be("refuse_all");
        (await ReadStateAsync(api)).Should().Be(Processing);

        // The same completion succeeds without the constraint, so it was the cause of the failure.
        await api.ExecuteAsync($"ALTER TABLE orders.{table} DROP CONSTRAINT refuse_all");
        await complete();
        (await ReadStateAsync(api)).Should().Be(Completed);
    }

    private static StartOrderProcessingResult InProgress(int seconds) =>
        new StartOrderProcessingResult.InProgress(TimeSpan.FromSeconds(seconds));

    private Task<OrdersApi> StartApiAsync() =>
        OrdersApi.StartAsync(postgres, services => services.AddSingleton<TimeProvider>(_clock));

    private static async Task<Guid> CreateAsync(OrdersApi api)
    {
        using var order = JsonDocument.Parse(await api.CreateOrderAsync());
        return order.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<StartOrderProcessingResult> StartAsync(
        OrdersApi api,
        Guid orderId,
        Func<Task>? beforeSaving = null)
    {
        await using var scope = api.CreateScope();
        return await CreateUseCase<StartOrderProcessingUseCase>(scope, beforeSaving)
            .ExecuteAsync(MessageId, orderId, Cancellation);
    }

    private static async Task<CompleteOrderProcessingResult> CompleteAsync(
        OrdersApi api,
        Guid orderId,
        Func<Task>? beforeSaving = null)
    {
        await using var scope = api.CreateScope();
        return await CreateUseCase<CompleteOrderProcessingUseCase>(scope, beforeSaving)
            .ExecuteAsync(MessageId, orderId, Cancellation);
    }

    /// <summary>Runs deliveries that save only after all of them read the order, so all try to change it.</summary>
    private static async Task RaceAsync(Func<Func<Task>, Task> deliver)
    {
        const int Deliveries = 5;
        var allRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reading = Deliveries;

        var outcomes = await Task.WhenAll(Enumerable.Range(0, Deliveries).Select(async _ =>
        {
            try
            {
                await deliver(WaitForTheOthersAsync);
                return true;
            }
            catch (ConcurrencyConflictException)
            {
                return false;
            }
        }));

        outcomes.Count(won => won).Should().Be(1);

        Task WaitForTheOthersAsync()
        {
            if (Interlocked.Decrement(ref reading) == 0)
            {
                allRead.SetResult();
            }

            return allRead.Task.WaitAsync(TimeSpan.FromSeconds(30), Cancellation);
        }
    }

    private static T CreateUseCase<T>(AsyncServiceScope scope, Func<Task>? beforeSaving)
        where T : notnull =>
        beforeSaving is null
            ? scope.ServiceProvider.GetRequiredService<T>()
            : ActivatorUtilities.CreateInstance<T>(
                scope.ServiceProvider,
                new InterruptedUnitOfWork(scope.ServiceProvider.GetRequiredService<IUnitOfWork>(), beforeSaving));

    private static async Task<StoredState> ReadStateAsync(OrdersApi api)
    {
        await using var command = api.Database.CreateCommand(
            """
            SELECT status, version,
                   (SELECT string_agg(status, ',' ORDER BY position(status IN 'Pending,Processing,Completed'))
                    FROM orders.order_status_history),
                   (SELECT count(*) FROM orders.inbox_messages),
                   (SELECT string_agg(
                               CASE event_type
                                   WHEN 'OrderStatusChanged'
                                       THEN concat_ws(' ', payload ->> 'status', payload ->> 'version')
                                   ELSE event_type
                               END,
                               ',' ORDER BY (payload ->> 'version')::int NULLS FIRST)
                    FROM orders.outbox_messages)
            FROM orders.orders
            """);
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        await reader.ReadAsync(Cancellation);

        return new StoredState(
            reader.GetString(0), reader.GetInt32(1), reader.GetString(2), reader.GetInt64(3), reader.GetString(4));
    }

    /// <summary>What the database has about its only order.</summary>
    private sealed record StoredState(string Status, int Version, string History, long Inbox, string Events);

    /// <summary>Lets another delivery finish after this one read the order and before it saves.</summary>
    private sealed class InterruptedUnitOfWork(IUnitOfWork inner, Func<Task> beforeSaving) : IUnitOfWork
    {
        public async Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            await beforeSaving();
            await inner.SaveChangesAsync(cancellationToken);
        }
    }
}
