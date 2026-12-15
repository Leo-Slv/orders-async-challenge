using OrderFlow.Core.Modules.Messaging.Contracts;
using OrderFlow.Core.Modules.Orders.Application;
using OrderFlow.Core.Modules.Orders.Application.Abstractions;
using OrderFlow.Core.Modules.Orders.Contracts.IntegrationEvents;
using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.UnitTests.Orders;

public sealed class OrderProcessingUseCaseTests
{
    private static readonly Guid MessageId = Guid.Parse("0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c48");
    private static readonly Guid OrderId = Guid.Parse("0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c47");
    private static readonly DateTimeOffset StartedAt = new(2026, 12, 15, 13, 45, 30, TimeSpan.Zero);

    private readonly RecordingStore _store = new() { Now = StartedAt };

    [Fact]
    public async Task Pending_order_starts_and_waits_the_whole_time()
    {
        _store.Order = InStatus(OrderStatus.Pending);

        (await StartAsync()).Should().Be(new StartOrderProcessingResult.InProgress(TimeSpan.FromSeconds(5)));

        _store.Order.Status.Should().Be(OrderStatus.Processing);
        _store.Order.History[^1].OccurredAt.Should().Be(StartedAt);
        (_store.Updates, _store.Saves).Should().Be((1, 1));
        _store.Inbox.Should().BeEmpty("the message is not completed yet");
        _store.SavedEvents.Should().Equal(
            new OrderStatusChanged(_store.Ids.Single(), OrderId, "Processing", Version: 2, StartedAt));
    }

    [Theory]
    [InlineData(OrderStatus.Processing, 2)]
    [InlineData(OrderStatus.Completed, 0)]
    public async Task Order_already_started_is_resumed_without_changes(OrderStatus status, int remainingSeconds)
    {
        _store.Order = InStatus(status);
        _store.Now = StartedAt.AddSeconds(3);

        (await StartAsync()).Should().Be(
            new StartOrderProcessingResult.InProgress(TimeSpan.FromSeconds(remainingSeconds)));

        AssertNothingChanged(status);
    }

    [Fact]
    public async Task Processing_order_is_completed_together_with_the_message()
    {
        _store.Order = InStatus(OrderStatus.Processing);
        _store.Now = StartedAt.AddSeconds(5);

        (await CompleteAsync()).Should().Be(CompleteOrderProcessingResult.Completed);

        _store.Order.Status.Should().Be(OrderStatus.Completed);
        _store.Order.History[^1].OccurredAt.Should().Be(_store.Now);
        _store.Inbox.Should().Equal(("order-processing", MessageId, _store.Now));
        (_store.Updates, _store.Saves).Should().Be((1, 1));
        _store.SavedEvents.Should().Equal(
            new OrderStatusChanged(_store.Ids.Single(), OrderId, "Completed", Version: 3, _store.Now));
    }

    [Fact]
    public async Task Event_has_the_instant_of_the_history_and_not_the_one_of_the_clock()
    {
        _store.Order = InStatus(OrderStatus.Processing);
        // The clock of this process is behind the one that started the order.
        _store.Now = StartedAt.AddSeconds(-1);

        await CompleteAsync();

        _store.Order.History[^1].OccurredAt.Should().Be(StartedAt);
        _store.SavedEvents.Should().ContainSingle().Which.OccurredAt.Should().Be(StartedAt);
    }

    [Fact]
    public async Task Order_completed_without_the_message_only_registers_it()
    {
        _store.Order = InStatus(OrderStatus.Completed);
        var version = _store.Order.Version;

        (await CompleteAsync()).Should().Be(CompleteOrderProcessingResult.Completed);

        _store.Order.Version.Should().Be(version);
        _store.Inbox.Should().ContainSingle();
        _store.Events.Should().BeEmpty("the status did not change");
        (_store.Updates, _store.Saves).Should().Be((0, 1));
    }

    [Fact]
    public async Task Pending_order_cannot_be_completed()
    {
        _store.Order = InStatus(OrderStatus.Pending);

        var complete = CompleteAsync;

        await complete.Should().ThrowAsync<InvalidOrderTransitionException>();
        AssertNothingChanged(OrderStatus.Pending);
    }

    [Theory]
    [InlineData(OrderStatus.Pending)]
    [InlineData(OrderStatus.Processing)]
    [InlineData(OrderStatus.Completed)]
    public async Task Message_already_completed_has_no_effect(OrderStatus status)
    {
        _store.Order = InStatus(status);
        _store.AlreadyCompleted = ("order-processing", MessageId);

        (await StartAsync()).Should().Be(new StartOrderProcessingResult.AlreadyHandled());
        (await CompleteAsync()).Should().Be(CompleteOrderProcessingResult.AlreadyHandled);

        AssertNothingChanged(status);
    }

    [Fact]
    public async Task Missing_order_has_its_own_result()
    {
        (await StartAsync()).Should().Be(new StartOrderProcessingResult.OrderNotFound());
        (await CompleteAsync()).Should().Be(CompleteOrderProcessingResult.OrderNotFound);

        _store.Inbox.Should().BeEmpty();
        _store.Events.Should().BeEmpty();
        _store.Saves.Should().Be(0);
    }

    private void AssertNothingChanged(OrderStatus status)
    {
        _store.Order!.Status.Should().Be(status);
        _store.Inbox.Should().BeEmpty();
        _store.Events.Should().BeEmpty();
        (_store.Updates, _store.Saves).Should().Be((0, 0));
    }

    private Task<StartOrderProcessingResult> StartAsync() =>
        new StartOrderProcessingUseCase(_store, _store, _store, _store, _store, _store)
            .ExecuteAsync(MessageId, OrderId, TestContext.Current.CancellationToken);

    private Task<CompleteOrderProcessingResult> CompleteAsync() =>
        new CompleteOrderProcessingUseCase(_store, _store, _store, _store, _store, _store)
            .ExecuteAsync(MessageId, OrderId, TestContext.Current.CancellationToken);

    private static Order InStatus(OrderStatus status)
    {
        var order = Order.Create(OrderId, "Maria Silva", "Teclado", 199.90m, StartedAt.AddMinutes(-1));
        if (status >= OrderStatus.Processing)
        {
            order.StartProcessing(StartedAt);
        }

        if (status >= OrderStatus.Completed)
        {
            order.Complete(StartedAt.AddSeconds(5));
        }

        return order;
    }

    /// <summary>Stands for every dependency, and counts what the use cases ask it to change.</summary>
    private sealed class RecordingStore
        : TimeProvider, IOrderRepository, IInbox, IOutbox, IUnitOfWork, IIdGenerator
    {
        public DateTimeOffset Now { get; set; }

        public Order? Order { get; set; }

        public (string Consumer, Guid MessageId)? AlreadyCompleted { get; set; }

        public List<(string Consumer, Guid MessageId, DateTimeOffset ProcessedAt)> Inbox { get; } = [];

        public List<IntegrationEvent> Events { get; } = [];

        /// <summary>Only the events registered before the changes were saved.</summary>
        public IReadOnlyList<IntegrationEvent> SavedEvents { get; private set; } = [];

        public List<Guid> Ids { get; } = [];

        public int Updates { get; private set; }

        public int Saves { get; private set; }

        public override DateTimeOffset GetUtcNow() => Now;

        public Task<Order?> FindAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Order?.Id == id ? Order : null);

        public void Update(Order order) => Updates++;

        public Task<bool> IsCompletedAsync(string consumer, Guid messageId, CancellationToken cancellationToken) =>
            Task.FromResult(AlreadyCompleted == (consumer, messageId));

        public void Complete(string consumer, Guid messageId, DateTimeOffset processedAt) =>
            Inbox.Add((consumer, messageId, processedAt));

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            Saves++;
            SavedEvents = [.. Events];
            return Task.CompletedTask;
        }

        public void Enqueue(IntegrationEvent integrationEvent) => Events.Add(integrationEvent);

        public Guid Create(DateTimeOffset instant)
        {
            instant.Should().Be(Now);
            Ids.Add(Guid.NewGuid());
            return Ids[^1];
        }

        public void Add(Order order) => throw new NotSupportedException();
    }
}
