using System.Text;

namespace OrderFlow.Core.Modules.Orders.Domain;

public sealed class Order
{
    public const int MaxTextLength = 200;
    public const decimal MaxAmount = 999_999_999.99m;
    public const int AmountDecimals = 2;

    /// <summary>How long an order stays in <see cref="OrderStatus.Processing"/> before it is completed.</summary>
    public static readonly TimeSpan ProcessingDuration = TimeSpan.FromSeconds(5);

    private readonly List<OrderStatusChange> _history;

    private Order(
        Guid id,
        string customer,
        string product,
        decimal amount,
        int version,
        IEnumerable<OrderStatusChange> history)
    {
        Id = id;
        Customer = customer;
        Product = product;
        Amount = amount;
        Version = version;
        _history = [.. history];
    }

    public Guid Id { get; }

    public string Customer { get; }

    public string Product { get; }

    /// <summary>In BRL, always with two decimal places.</summary>
    public decimal Amount { get; }

    /// <summary>Starts at 1 and grows with each transition.</summary>
    public int Version { get; private set; }

    /// <summary>Every status the order reached, from first to last.</summary>
    public IReadOnlyList<OrderStatusChange> History => _history.AsReadOnly();

    public OrderStatus Status => _history[^1].Status;

    public DateTimeOffset CreatedAt => _history[0].OccurredAt;

    public static Order Create(Guid id, string customer, string product, decimal amount, DateTimeOffset createdAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("The id is required.", nameof(id));
        }

        if (amount is <= 0 or > MaxAmount || decimal.Round(amount, AmountDecimals) != amount)
        {
            throw new ArgumentOutOfRangeException(nameof(amount));
        }

        return new Order(
            id,
            NormalizeText(customer, nameof(customer)),
            NormalizeText(product, nameof(product)),
            // Adding 0.00 gives the number two decimal places even when it had fewer.
            decimal.Round(amount, AmountDecimals) + 0.00m,
            version: 1,
            [new OrderStatusChange(OrderStatus.Pending, Normalize(createdAt))]);
    }

    /// <summary>Rebuilds a stored order. Nothing happens to it, so history and version stay as they were.</summary>
    /// <param name="history">Every status the order reached, from first to last.</param>
    public static Order Rehydrate(
        Guid id,
        string customer,
        string product,
        decimal amount,
        int version,
        IReadOnlyCollection<OrderStatusChange> history)
    {
        if (history.Count == 0)
        {
            throw new ArgumentException("An order always has a history.", nameof(history));
        }

        return new Order(id, customer, product, amount, version, history);
    }

    public void StartProcessing(DateTimeOffset occurredAt) =>
        ChangeStatus(OrderStatus.Pending, OrderStatus.Processing, occurredAt);

    public void Complete(DateTimeOffset occurredAt) =>
        ChangeStatus(OrderStatus.Processing, OrderStatus.Completed, occurredAt);

    /// <summary>
    /// Returns what is left of the processing, counted from its recorded start, so that resuming it does not
    /// begin the wait again. Always between zero and <see cref="ProcessingDuration"/>, even if the start was
    /// recorded by a process with a different clock.
    /// </summary>
    public TimeSpan GetRemainingProcessingTime(DateTimeOffset now)
    {
        if (Status == OrderStatus.Pending)
        {
            throw new InvalidOperationException("The processing has not started.");
        }

        if (Status == OrderStatus.Completed)
        {
            return TimeSpan.Zero;
        }

        var remaining = _history[^1].OccurredAt + ProcessingDuration - Normalize(now);

        return TimeSpan.FromTicks(Math.Clamp(remaining.Ticks, 0, ProcessingDuration.Ticks));
    }

    /// <summary>Counts characters as PostgreSQL does: an emoji is one, not the two of <c>string.Length</c>.</summary>
    internal static int CountCharacters(string text) => text.EnumerateRunes().Count();

    private void ChangeStatus(OrderStatus from, OrderStatus to, DateTimeOffset occurredAt)
    {
        if (Status != from)
        {
            throw new InvalidOrderTransitionException(Status, to);
        }

        // Another process, with a clock ahead of this one, may have recorded the previous change.
        var previous = _history[^1].OccurredAt;
        var instant = Normalize(occurredAt);
        _history.Add(new OrderStatusChange(to, instant < previous ? previous : instant));
        Version++;
    }

    private static string NormalizeText(string text, string parameter)
    {
        var trimmed = text.Trim();

        return trimmed.Length > 0 && CountCharacters(trimmed) <= MaxTextLength && !trimmed.Any(char.IsControl)
            ? trimmed
            : throw new ArgumentException(
                $"The text must have 1 to {MaxTextLength} characters, none of them control characters.", parameter);
    }

    /// <summary>
    /// Converts to UTC with microseconds, the precision of PostgreSQL. Otherwise the order just created
    /// would not be equal to the same order read back.
    /// </summary>
    private static DateTimeOffset Normalize(DateTimeOffset instant) =>
        new(instant.UtcTicks - (instant.UtcTicks % TimeSpan.TicksPerMicrosecond), TimeSpan.Zero);
}
