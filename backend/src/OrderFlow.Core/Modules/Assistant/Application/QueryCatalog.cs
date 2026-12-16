using System.Text.Json;
using OrderFlow.Core.Modules.Assistant.Application.Abstractions;
using OrderFlow.Core.Modules.Orders.Contracts;

namespace OrderFlow.Core.Modules.Assistant.Application;

/// <summary>The only queries that exist for the model. All of them just read totals.</summary>
internal static class QueryCatalog
{
    private const string PeriodSchema =
        """
        {
          "type": "object",
          "properties": {
            "period": {
              "type": "string",
              "enum": ["Today", "ThisMonth", "AllTime"],
              "description": "Today: hoje. ThisMonth: o mês atual. AllTime: todo o histórico."
            }
          },
          "required": ["period"],
          "additionalProperties": false
        }
        """;

    private const string EmptySchema =
        """{ "type": "object", "properties": {}, "required": [], "additionalProperties": false }""";

    private static readonly IReadOnlyList<Entry> Entries =
    [
        ForPeriod(
            "count_created_orders",
            "Quantidade de pedidos criados no período, qualquer que seja o status atual.",
            async (orders, period, range, cancellationToken) =>
                new QueryResult.CreatedOrders(period, await orders.CountCreatedAsync(range, cancellationToken))),
        new(
            new ToolDefinition(
                "count_orders_by_status",
                "Quantidade de pedidos que estão agora em cada status: Pendente, Processando e Finalizado.",
                EmptySchema),
            arguments => arguments.EnumerateObject().Any()
                ? null
                : new Query("count_orders_by_status", null, async (orders, _, cancellationToken) =>
                {
                    var counts = await orders.CountByStatusAsync(cancellationToken);
                    return new QueryResult.OrdersByStatus(counts.Pending, counts.Processing, counts.Completed);
                })),
        ForPeriod(
            "get_average_approval_time",
            "Tempo médio para aprovar um pedido, de Pendente até Finalizado, dos que foram finalizados no período.",
            async (orders, period, range, cancellationToken) =>
            {
                var time = await orders.GetApprovalTimeAsync(range, cancellationToken);
                return new QueryResult.ApprovalTime(
                    period,
                    time.Count,
                    time.Average is { } average ? Math.Round((decimal)average.TotalSeconds, 2) : null);
            }),
        ForPeriod(
            "get_completed_orders_total",
            "Valor total em reais e quantidade dos pedidos que foram finalizados no período.",
            async (orders, period, range, cancellationToken) =>
            {
                var completed = await orders.GetCompletedTotalAsync(range, cancellationToken);
                return new QueryResult.CompletedTotal(period, completed.Count, completed.Total);
            }),
    ];

    private delegate Task<QueryResult> RunForPeriod(
        IOrderAnalytics orders, Period period, InstantRange range, CancellationToken cancellationToken);

    public static IReadOnlyList<ToolDefinition> Definitions { get; } = [.. Entries.Select(entry => entry.Definition)];

    /// <summary>Returns null if the query does not exist or its arguments are not exactly the expected ones.</summary>
    public static Query? Read(ToolCall call)
    {
        var entry = Entries.SingleOrDefault(entry => entry.Definition.Name == call.Name);
        if (entry is null)
        {
            return null;
        }

        try
        {
            using var arguments = JsonDocument.Parse(call.Arguments);

            return arguments.RootElement.ValueKind == JsonValueKind.Object ? entry.Read(arguments.RootElement) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Entry ForPeriod(string name, string description, RunForPeriod run) => new(
        new ToolDefinition(name, description, PeriodSchema),
        arguments => ReadPeriod(arguments) is { } period
            ? new Query(name, period, (orders, now, cancellationToken) =>
                run(orders, period, period.ToRange(now), cancellationToken))
            : null);

    private static Period? ReadPeriod(JsonElement arguments)
    {
        var fields = arguments.EnumerateObject().ToList();
        if (fields is not [{ Name: "period", Value.ValueKind: JsonValueKind.String }])
        {
            return null;
        }

        // Compared by name: Enum.TryParse would also accept numbers.
        foreach (var period in Enum.GetValues<Period>())
        {
            if (fields[0].Value.ValueEquals(period.ToString()))
            {
                return period;
            }
        }

        return null;
    }

    private sealed record Entry(ToolDefinition Definition, Func<JsonElement, Query?> Read);
}

/// <summary>A query already checked. The name and the period identify it.</summary>
internal sealed record Query(
    string Name,
    Period? Period,
    Func<IOrderAnalytics, DateTimeOffset, CancellationToken, Task<QueryResult>> RunAsync)
{
    public (string, Period?) Key => (Name, Period);
}
