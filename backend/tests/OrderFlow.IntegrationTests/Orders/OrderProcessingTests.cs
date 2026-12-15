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

    private static readonly StoredState Pending = new("Pending", Version: 1, "Pending", Inbox: 0);
    private static readonly StoredState Processing = new("Processing", Version: 2, "Pending,Processing", Inbox: 0);
    private static readonly StoredState Completed =
        new("Completed", Version: 3, "Pending,Processing,Completed", Inbox: 1);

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
        (await ReadStateAsync(api)).Should().Be(Completed with { Inbox = 0 });

        (await StartAsync(api, id)).Should().Be(InProgress(seconds: 0));
        (await CompleteAsync(api, id)).Should().Be(CompleteOrderProcessingResult.Completed);

        (await ReadStateAsync(api)).Should().Be(Completed);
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
        (await ReadStateAsync(api)).Should().Be(Completed);
    }

    [Theory]
    [InlineData("orders")]
    [InlineData("order_status_history")]
    [InlineData("inbox_messages")]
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
                   (SELECT count(*) FROM orders.inbox_messages)
            FROM orders.orders
            """);
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        await reader.ReadAsync(Cancellation);

        return new StoredState(reader.GetString(0), reader.GetInt32(1), reader.GetString(2), reader.GetInt64(3));
    }

    /// <summary>What the database has about its only order.</summary>
    private sealed record StoredState(string Status, int Version, string History, long Inbox);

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
