using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderFlow.IntegrationTests.Orders;

namespace OrderFlow.IntegrationTests.Migrator;

public sealed class OrdersMigrationTests(PostgresServer postgres)
{
    private const string PhaseOne = "CreateOrdersSchema";

    private static readonly string[] ExpectedColumns =
    [
        "order_status_history.order_id uuid not null",
        "order_status_history.status character varying(20) not null",
        "order_status_history.occurred_at timestamp with time zone not null",
        "orders.id uuid not null",
        "orders.customer character varying(200) not null",
        "orders.product character varying(200) not null",
        "orders.amount numeric(18,2) not null",
        "orders.status character varying(20) not null",
        "orders.created_at timestamp with time zone not null",
        "orders.version integer not null",
        "outbox_messages.id uuid not null",
        "outbox_messages.correlation_id uuid not null",
        "outbox_messages.event_type character varying(100) not null",
        "outbox_messages.payload jsonb not null",
        "outbox_messages.occurred_at timestamp with time zone not null",
    ];

    private static readonly string[] ExpectedIndexes =
        ["pk_order_status_history", "pk_orders", "pk_outbox_messages"];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Applies_to_an_empty_database()
    {
        var connectionString = await postgres.CreateEmptyDatabaseAsync();

        await RunMigratorAsync(connectionString);

        await AssertTablesAsync(connectionString);
    }

    [Fact]
    public async Task Applies_to_the_database_of_phase_one()
    {
        var connectionString = await postgres.CreateEmptyDatabaseAsync();
        await MigrateAsync(connectionString, PhaseOne);
        (await SchemaExistsAsync(connectionString)).Should().BeTrue();
        (await ReadColumnsAsync(connectionString)).Should().BeEmpty();

        await RunMigratorAsync(connectionString);

        await AssertTablesAsync(connectionString);
    }

    [Fact]
    public async Task Can_be_reverted_and_applied_again()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync();
        await AssertTablesAsync(connectionString);

        await MigrateAsync(connectionString, PhaseOne);
        (await SchemaExistsAsync(connectionString)).Should().BeTrue();
        (await ReadColumnsAsync(connectionString)).Should().BeEmpty();

        await MigrateAsync(connectionString, target: null);
        await AssertTablesAsync(connectionString);

        await MigrateAsync(connectionString, "0");
        (await SchemaExistsAsync(connectionString)).Should().BeFalse();
    }

    [Theory]
    [InlineData("0", "Pending", "ck_orders_amount")]
    [InlineData("-1", "Pending", "ck_orders_amount")]
    [InlineData("1", "Pendente", "ck_orders_status")]
    public async Task Orders_table_refuses_invalid_values(string amount, string status, string constraint) =>
        await AssertRefusedAsync(
            $"INSERT INTO orders.orders VALUES (gen_random_uuid(), 'a', 'b', {amount}, '{status}', now(), 1)",
            constraint);

    [Theory]
    [InlineData("Pendente", "ck_order_status_history_status")]
    [InlineData("Pending", "fk_order_status_history_orders")]
    public async Task History_table_refuses_unknown_statuses_and_orders(string status, string constraint) =>
        await AssertRefusedAsync(
            $"INSERT INTO orders.order_status_history VALUES (gen_random_uuid(), '{status}', now())",
            constraint);

    private async Task AssertRefusedAsync(string insert, string constraint)
    {
        await using var dataSource = NpgsqlDataSource.Create(await postgres.CreateMigratedDatabaseAsync());
        await using var command = dataSource.CreateCommand(insert);

        var execute = () => command.ExecuteNonQueryAsync(Cancellation);

        (await execute.Should().ThrowAsync<PostgresException>()).Which.ConstraintName.Should().Be(constraint);
    }

    private static async Task RunMigratorAsync(string connectionString)
    {
        var (exitCode, output) = await MigratorProcess.RunAsync(connectionString, Cancellation);
        exitCode.Should().Be(0, output);
    }

    private static async Task MigrateAsync(string connectionString, string? target)
    {
        await using var context = PostgresServer.CreateContext(connectionString);
        await context.Database.MigrateAsync(target, Cancellation);
    }

    private static async Task AssertTablesAsync(string connectionString)
    {
        (await ReadColumnsAsync(connectionString)).Should().BeEquivalentTo(ExpectedColumns);
        (await ReadAsync(connectionString, "SELECT indexname::text FROM pg_indexes WHERE schemaname = 'orders'"))
            .Should().BeEquivalentTo(ExpectedIndexes);
    }

    private static Task<List<string>> ReadColumnsAsync(string connectionString) => ReadAsync(
        connectionString,
        """
        SELECT c.relname || '.' || a.attname || ' ' || format_type(a.atttypid, a.atttypmod)
               || CASE WHEN a.attnotnull THEN ' not null' ELSE ' null' END
        FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid
        WHERE c.relnamespace = to_regnamespace('orders') AND c.relkind = 'r'
              AND a.attnum > 0 AND NOT a.attisdropped
        """);

    private static async Task<bool> SchemaExistsAsync(string connectionString) =>
        (await ReadAsync(connectionString, "SELECT nspname::text FROM pg_namespace WHERE nspname = 'orders'"))
            .Count == 1;

    private static async Task<List<string>> ReadAsync(string connectionString, string sql)
    {
        await using var dataSource = NpgsqlDataSource.Create(connectionString);
        await using var command = dataSource.CreateCommand(sql);
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        var rows = new List<string>();
        while (await reader.ReadAsync(Cancellation))
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }
}
