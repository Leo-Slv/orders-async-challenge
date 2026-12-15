using System.Globalization;
using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.UnitTests.Orders;

public sealed class OrderTests
{
    private static readonly Guid Id = Guid.Parse("0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c47");
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 15, 13, 45, 30, TimeSpan.Zero);

    [Fact]
    public void New_order_is_pending_with_its_first_history_entry()
    {
        var order = Order.Create(Id, "Maria Silva", "Teclado", 199.90m, CreatedAt);

        order.Id.Should().Be(Id);
        order.Customer.Should().Be("Maria Silva");
        order.Product.Should().Be("Teclado");
        order.Amount.Should().Be(199.90m);
        order.Status.Should().Be(OrderStatus.Pending);
        order.CreatedAt.Should().Be(CreatedAt);
        order.Version.Should().Be(1);
        order.History.Should().Equal(new OrderStatusChange(OrderStatus.Pending, CreatedAt));
    }

    [Theory]
    [InlineData("10", "10.00")]
    [InlineData("10.5", "10.50")]
    [InlineData("10.000", "10.00")]
    public void Amount_always_has_two_decimal_places(string amount, string expected)
    {
        var order = Order.Create(Id, "a", "b", Parse(amount), CreatedAt);

        // Decimal values compare equal whatever their number of places; their text does not.
        Format(order.Amount).Should().Be(expected);
    }

    [Fact]
    public void Instants_are_converted_to_utc_and_truncated_to_microseconds()
    {
        var local = new DateTimeOffset(2026, 12, 15, 10, 45, 30, TimeSpan.FromHours(-3)).AddTicks(1_234_567);

        var order = Order.Create(Id, "a", "b", 1m, local);
        order.StartProcessing(local);

        order.History.Should().AllSatisfy(change =>
        {
            change.OccurredAt.Offset.Should().Be(TimeSpan.Zero);
            change.OccurredAt.Should().Be(CreatedAt.AddTicks(1_234_560));
        });
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1000000000")]
    [InlineData("1.001")]
    public void Invalid_amount_is_refused(string amount)
    {
        var create = () => Order.Create(Id, "a", "b", Parse(amount), CreatedAt);

        create.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Invalid_text_is_refused()
    {
        foreach (var text in new[] { "", "  ", "a\0b", new string('a', Order.MaxTextLength + 1) })
        {
            var withCustomer = () => Order.Create(Id, text, "b", 1m, CreatedAt);
            var withProduct = () => Order.Create(Id, "a", text, 1m, CreatedAt);

            withCustomer.Should().Throw<ArgumentException>().WithParameterName("customer");
            withProduct.Should().Throw<ArgumentException>().WithParameterName("product");
        }
    }

    [Fact]
    public void Empty_id_is_refused()
    {
        var create = () => Order.Create(Guid.Empty, "a", "b", 1m, CreatedAt);

        create.Should().Throw<ArgumentException>().WithParameterName("id");
    }

    [Fact]
    public void Each_transition_adds_to_the_history_and_to_the_version()
    {
        var order = InStatus(OrderStatus.Pending);

        order.StartProcessing(CreatedAt.AddSeconds(1));

        order.Status.Should().Be(OrderStatus.Processing);
        order.Version.Should().Be(2);

        order.Complete(CreatedAt.AddSeconds(6));

        order.Status.Should().Be(OrderStatus.Completed);
        order.Version.Should().Be(3);
        order.CreatedAt.Should().Be(CreatedAt);
        order.History.Should().Equal(
            new OrderStatusChange(OrderStatus.Pending, CreatedAt),
            new OrderStatusChange(OrderStatus.Processing, CreatedAt.AddSeconds(1)),
            new OrderStatusChange(OrderStatus.Completed, CreatedAt.AddSeconds(6)));
    }

    // With the test above, these cover every combination of status and transition.
    [Theory]
    [InlineData(OrderStatus.Pending, OrderStatus.Completed)]
    [InlineData(OrderStatus.Processing, OrderStatus.Processing)]
    [InlineData(OrderStatus.Completed, OrderStatus.Processing)]
    [InlineData(OrderStatus.Completed, OrderStatus.Completed)]
    public void Transition_out_of_sequence_is_refused_without_changing_the_order(OrderStatus from, OrderStatus to)
    {
        var order = InStatus(from);
        var version = order.Version;
        var history = order.History.ToList();

        var change = () =>
        {
            if (to == OrderStatus.Processing)
            {
                order.StartProcessing(CreatedAt.AddHours(1));
            }
            else
            {
                order.Complete(CreatedAt.AddHours(1));
            }
        };

        var exception = change.Should().Throw<InvalidOrderTransitionException>().Which;
        (exception.From, exception.To).Should().Be((from, to));
        order.Status.Should().Be(from);
        order.Version.Should().Be(version);
        order.History.Should().Equal(history);
    }

    [Fact]
    public void Transition_is_never_earlier_than_the_previous_one()
    {
        var order = InStatus(OrderStatus.Pending);

        order.StartProcessing(CreatedAt.AddSeconds(-10));
        order.Complete(CreatedAt.AddSeconds(-5));

        order.History.Select(change => change.OccurredAt).Should().AllBeEquivalentTo(CreatedAt);
    }

    [Fact]
    public void Rehydrated_order_keeps_its_state_and_goes_on_from_there()
    {
        var order = Order.Rehydrate(
            Id,
            "Maria Silva",
            "Teclado",
            199.90m,
            version: 2,
            [
                new OrderStatusChange(OrderStatus.Pending, CreatedAt),
                new OrderStatusChange(OrderStatus.Processing, CreatedAt.AddSeconds(1)),
            ]);

        order.Status.Should().Be(OrderStatus.Processing);
        order.CreatedAt.Should().Be(CreatedAt);
        order.Version.Should().Be(2);
        order.History.Should().HaveCount(2);

        order.Complete(CreatedAt.AddSeconds(6));

        order.Version.Should().Be(3);
        order.History.Should().HaveCount(3);
    }

    [Fact]
    public void Order_without_history_cannot_be_rehydrated()
    {
        var rehydrate = () => Order.Rehydrate(Id, "a", "b", 1m, version: 1, []);

        rehydrate.Should().Throw<ArgumentException>().WithParameterName("history");
    }

    // Elapsed milliseconds since the recorded start. They are negative when this clock is behind.
    [Theory]
    [InlineData(0, 5000)]
    [InlineData(3000, 2000)]
    [InlineData(4999, 1)]
    [InlineData(5000, 0)]
    [InlineData(3_600_000, 0)]
    [InlineData(-1, 5000)]
    [InlineData(-3_600_000, 5000)]
    public void Remaining_time_counts_from_the_start_and_stays_within_the_limits(int elapsed, int expected)
    {
        var order = InStatus(OrderStatus.Processing);
        var startedAt = order.History[^1].OccurredAt;

        order.GetRemainingProcessingTime(startedAt.AddMilliseconds(elapsed))
            .Should().Be(TimeSpan.FromMilliseconds(expected));
    }

    [Fact]
    public void Remaining_time_is_complete_at_the_instant_of_the_start()
    {
        // The recorded instant loses the last digit, which must not shorten the wait.
        var now = CreatedAt.AddTicks(1_234_567);
        var order = InStatus(OrderStatus.Pending);
        order.StartProcessing(now);

        order.GetRemainingProcessingTime(now).Should().Be(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Completed_order_has_no_remaining_time() =>
        InStatus(OrderStatus.Completed).GetRemainingProcessingTime(CreatedAt).Should().Be(TimeSpan.Zero);

    [Fact]
    public void Pending_order_has_no_processing_to_measure()
    {
        var measure = () => InStatus(OrderStatus.Pending).GetRemainingProcessingTime(CreatedAt);

        measure.Should().Throw<InvalidOperationException>();
    }

    private static Order InStatus(OrderStatus status)
    {
        var order = Order.Create(Id, "Maria Silva", "Teclado", 199.90m, CreatedAt);
        if (status >= OrderStatus.Processing)
        {
            order.StartProcessing(CreatedAt.AddSeconds(1));
        }

        if (status >= OrderStatus.Completed)
        {
            order.Complete(CreatedAt.AddSeconds(6));
        }

        return order;
    }

    private static decimal Parse(string number) =>
        decimal.Parse(number, CultureInfo.InvariantCulture);

    private static string Format(decimal number) =>
        number.ToString(CultureInfo.InvariantCulture);
}
