using System.Globalization;
using OrderFlow.Core.Modules.Messaging.Contracts;
using OrderFlow.Core.Modules.Orders.Application;
using OrderFlow.Core.Modules.Orders.Application.Abstractions;
using OrderFlow.Core.Modules.Orders.Contracts.IntegrationEvents;
using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.UnitTests.Orders;

public sealed class CreateOrderUseCaseTests
{
    private const string Emoji = "\U0001F600";

    private readonly RecordingStore _store = new();

    [Fact]
    public async Task Valid_order_is_saved_with_its_event()
    {
        var result = await CreateAsync(new CreateOrderCommand(" Maria Silva ", "\tTeclado\n", 199.9m));

        var created = result.Should().BeOfType<CreateOrderResult.Created>().Which.Order;
        created.Should().Be(new OrderSummary(
            _store.Ids[0],
            "Maria Silva",
            "Teclado",
            199.90m,
            OrderStatus.Pending,
            RecordingStore.Now,
            Version: 1));
        _store.SavedOrders.Should().ContainSingle().Which.Id.Should().Be(created.Id);
        _store.SavedEvents.Should().ContainSingle().Which.Should().Be(
            new OrderCreated(_store.Ids[1], created.Id, created.CreatedAt));
    }

    [Fact]
    public async Task Text_at_the_limits_is_accepted()
    {
        foreach (var text in new[] { "a", new string('a', 200), string.Concat(Enumerable.Repeat(Emoji, 200)) })
        {
            (await CreateAsync(new CreateOrderCommand(text, text, 1m)))
                .Should().BeOfType<CreateOrderResult.Created>();
        }
    }

    [Theory]
    [InlineData("0.01")]
    [InlineData("10.000")]
    [InlineData("999999999.99")]
    public async Task Amount_at_the_limits_is_accepted(string amount) =>
        (await CreateAsync(new CreateOrderCommand("a", "b", Parse(amount))))
            .Should().BeOfType<CreateOrderResult.Created>();

    public static TheoryData<string?, string> InvalidTexts => new()
    {
        { null, "Informe o {0} como texto." },
        { "", "O {0} não pode ficar em branco." },
        { " \t\n ", "O {0} não pode ficar em branco." },
        { new string('a', 201), "O {0} deve ter no máximo 200 caracteres." },
        { string.Concat(Enumerable.Repeat(Emoji, 201)), "O {0} deve ter no máximo 200 caracteres." },
        { "a\0b", "O {0} não pode ter caracteres de controle." },
        { "a\nb", "O {0} não pode ter caracteres de controle." },
        { "a\u007fb", "O {0} não pode ter caracteres de controle." },
        { "a\u0085b", "O {0} não pode ter caracteres de controle." },
    };

    [Theory]
    [MemberData(nameof(InvalidTexts), DisableDiscoveryEnumeration = true)]
    public async Task Invalid_text_is_refused(string? text, string message)
    {
        await AssertRefusedAsync(
            new CreateOrderCommand(text, "b", 1m), ("customer", string.Format(message, "cliente")));
        await AssertRefusedAsync(
            new CreateOrderCommand("a", text, 1m), ("product", string.Format(message, "produto")));
    }

    [Theory]
    [InlineData(null, "Informe o valor como número, com no máximo duas casas decimais.")]
    [InlineData("0", "O valor deve ser maior que zero.")]
    [InlineData("-0.01", "O valor deve ser maior que zero.")]
    [InlineData("1000000000", "O valor deve ser de no máximo 999.999.999,99.")]
    [InlineData("999999999.991", "O valor deve ser de no máximo 999.999.999,99.")]
    [InlineData("10.001", "O valor deve ter no máximo duas casas decimais.")]
    public async Task Invalid_amount_is_refused(string? amount, string message) =>
        await AssertRefusedAsync(
            new CreateOrderCommand("a", "b", amount is null ? null : Parse(amount)), ("amount", message));

    [Fact]
    public async Task Every_invalid_field_is_reported() =>
        await AssertRefusedAsync(
            new CreateOrderCommand("", null, 0m),
            ("customer", "O cliente não pode ficar em branco."),
            ("product", "Informe o produto como texto."),
            ("amount", "O valor deve ser maior que zero."));

    private async Task AssertRefusedAsync(CreateOrderCommand command, params (string Field, string Message)[] expected)
    {
        var result = await CreateAsync(command);

        result.Should().BeOfType<CreateOrderResult.Invalid>().Which.Errors
            .Select(error => (error.Key, error.Value.Single()))
            .Should().Equal(expected);
        _store.Registered.Should().Be(0);
        _store.SavedOrders.Should().BeEmpty();
    }

    private Task<CreateOrderResult> CreateAsync(CreateOrderCommand command) =>
        new CreateOrderUseCase(_store, _store, _store, _store, _store)
            .ExecuteAsync(command, TestContext.Current.CancellationToken);

    private static decimal Parse(string number) => decimal.Parse(number, CultureInfo.InvariantCulture);

    /// <summary>Stands for every dependency, so that only what was saved together counts as saved.</summary>
    private sealed class RecordingStore : TimeProvider, IOrderRepository, IOutbox, IUnitOfWork, IIdGenerator
    {
        public static readonly DateTimeOffset Now = new(2026, 12, 15, 13, 45, 30, TimeSpan.Zero);

        private readonly List<Order> _orders = [];
        private readonly List<IntegrationEvent> _events = [];

        public List<Guid> Ids { get; } = [];

        public IReadOnlyList<Order> SavedOrders { get; private set; } = [];

        public IReadOnlyList<IntegrationEvent> SavedEvents { get; private set; } = [];

        public int Registered => _orders.Count + _events.Count;

        public override DateTimeOffset GetUtcNow() => Now;

        public Guid Create(DateTimeOffset instant)
        {
            instant.Should().Be(Now);
            Ids.Add(Guid.NewGuid());
            return Ids[^1];
        }

        public void Add(Order order) => _orders.Add(order);

        public void Enqueue(IntegrationEvent integrationEvent) => _events.Add(integrationEvent);

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SavedOrders = [.. _orders];
            SavedEvents = [.. _events];
            return Task.CompletedTask;
        }

        public Task<Order?> FindAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();

        public void Update(Order order) => throw new NotSupportedException();
    }
}
