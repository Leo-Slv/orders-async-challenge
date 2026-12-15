using System.Net;

namespace OrderFlow.IntegrationTests.Orders;

public sealed class OrderAtomicityTests(PostgresServer postgres)
{
    [Theory]
    [InlineData("orders")]
    [InlineData("order_status_history")]
    [InlineData("outbox_messages")]
    public async Task Nothing_is_stored_when_one_of_the_tables_refuses_the_row(string table)
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        await api.ExecuteAsync($"ALTER TABLE orders.{table} ADD CONSTRAINT refuse_all CHECK (false) NOT VALID");

        await AssertNothingIsStoredAsync(api);

        // The same request succeeds without the constraint, so it was the cause of the failure.
        await api.ExecuteAsync($"ALTER TABLE orders.{table} DROP CONSTRAINT refuse_all");
        await api.CreateOrderAsync();
        (await api.CountRowsAsync()).Should().Be((1, 1, 1));
    }

    [Fact]
    public async Task Nothing_is_stored_when_the_outbox_fails_after_every_row_was_written()
    {
        await using var api = await OrdersApi.StartAsync(postgres);

        // A deferred trigger runs on commit. This one fails only if the order and its history were
        // written by the same transaction as the message.
        await api.ExecuteAsync(
            """
            CREATE FUNCTION refuse_commit() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF EXISTS (SELECT FROM orders.orders
                           WHERE id = NEW.correlation_id AND xmin = pg_current_xact_id()::xid)
                    AND EXISTS (SELECT FROM orders.order_status_history
                                WHERE order_id = NEW.correlation_id AND xmin = pg_current_xact_id()::xid) THEN
                    RAISE EXCEPTION 'refused on commit';
                END IF;
                RETURN NULL;
            END $$;
            CREATE CONSTRAINT TRIGGER refuse_commit AFTER INSERT ON orders.outbox_messages
                DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION refuse_commit();
            """);

        await AssertNothingIsStoredAsync(api);

        await api.ExecuteAsync("DROP TRIGGER refuse_commit ON orders.outbox_messages");
        await api.CreateOrderAsync();
        (await api.CountRowsAsync()).Should().Be((1, 1, 1));
    }

    private static async Task AssertNothingIsStoredAsync(OrdersApi api)
    {
        using var response = await api.PostAsync("""{"customer":"a","product":"b","amount":1}""");

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))
            .Should().Be(ErrorResponseTests.InternalError);
        (await api.CountRowsAsync()).Should().Be((0, 0, 0));
    }
}
