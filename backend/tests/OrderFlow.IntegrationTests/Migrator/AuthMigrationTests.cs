using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderFlow.IntegrationTests.Orders;

namespace OrderFlow.IntegrationTests.Migrator;

public sealed class AuthMigrationTests(PostgresServer postgres)
{
    private const string Tables =
        "SELECT table_name::text FROM information_schema.tables WHERE table_schema = 'auth' ORDER BY 1";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Applies_to_an_empty_database()
    {
        var connectionString = await postgres.CreateEmptyDatabaseAsync();

        await RunMigratorAsync(connectionString);

        (await ReadAsync(connectionString, Tables))
            .Should().Equal("__EFMigrationsHistory", "refresh_tokens", "sessions", "users");
        (await ReadAsync(connectionString, "SELECT indexname::text FROM pg_indexes WHERE schemaname = 'auth'"))
            .Should().BeEquivalentTo(
                "PK___EFMigrationsHistory",
                "pk_users",
                "ux_users_email",
                "pk_sessions",
                "ix_sessions_user_id",
                "pk_refresh_tokens",
                "ix_refresh_tokens_session_id");
    }

    [Fact]
    public async Task Applies_to_the_database_of_phase_eight_and_keeps_its_orders()
    {
        var connectionString = await postgres.CreateEmptyDatabaseAsync();
        await using (var orders = PostgresServer.CreateContext(connectionString))
        {
            await orders.Database.MigrateAsync(Cancellation);
        }

        const string history = """SELECT "MigrationId"::text FROM "__EFMigrationsHistory" ORDER BY 1""";
        var applied = await ReadAsync(connectionString, history);
        await ReadAsync(
            connectionString,
            "INSERT INTO orders.orders VALUES (gen_random_uuid(), 'a', 'b', 1, 'Pending', now(), 1)");

        await RunMigratorAsync(connectionString);
        await RunMigratorAsync(connectionString);

        (await ReadAsync(connectionString, history)).Should().Equal(applied, "each module has its own history");
        (await ReadAsync(connectionString, "SELECT count(*)::text FROM orders.orders")).Should().Equal("1");
        (await ReadAsync(connectionString, Tables)).Should().HaveCount(4);
    }

    [Fact]
    public async Task Can_be_reverted_and_applied_again()
    {
        await using var context = PostgresServer.CreateAuthContext(await postgres.CreateMigratedDatabaseAsync());

        await context.Database.MigrateAsync("0", Cancellation);
        (await context.Database.GetAppliedMigrationsAsync(Cancellation)).Should().BeEmpty();
        await context.Database.MigrateAsync(Cancellation);

        (await context.Database.GetPendingMigrationsAsync(Cancellation)).Should().BeEmpty();
    }

    [Fact]
    public void Migrations_match_the_model()
    {
        using var context = PostgresServer.CreateAuthContext("Host=unused");

        context.Database.HasPendingModelChanges().Should().BeFalse();
    }

    private static async Task RunMigratorAsync(string connectionString)
    {
        var (exitCode, output) = await MigratorProcess.RunAsync(connectionString, Cancellation);
        exitCode.Should().Be(0, output);
        output.Should().NotContain("fail:");
    }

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
