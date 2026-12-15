using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace OrderFlow.IntegrationTests.Orders;

public sealed class CreateOrderTests(PostgresServer postgres)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Created_order_is_found_at_its_location()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        var before = DateTime.UtcNow.AddMilliseconds(-1);

        using var response = await api.PostAsync(
            """{ "customer": " João & Cia ", "product": "Teclado", "amount": 10 }""");

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        var body = await response.Content.ReadAsStringAsync(Cancellation);
        using var order = JsonDocument.Parse(body);
        var id = order.RootElement.GetProperty("id").GetGuid();
        var createdAt = order.RootElement.GetProperty("createdAt");
        id.Version.Should().Be(7);
        createdAt.GetDateTime().Should().BeOnOrAfter(before).And.BeOnOrBefore(DateTime.UtcNow);
        createdAt.GetString().Should().EndWith("Z");
        response.Headers.Location!.OriginalString.Should().Be($"/orders/{id}");

        // The texts are compared, not the values: number and date formats are part of the contract.
        body.Should().Be(
            $$"""{"id":"{{id}}","customer":"João & Cia","product":"Teclado","amount":10.00,"status":"Pending","createdAt":{{createdAt.GetRawText()}},"version":1}""");
        (await api.Client.GetStringAsync(response.Headers.Location, Cancellation)).Should().Be(
            $$"""{{body[..^1]}},"history":[{"status":"Pending","occurredAt":{{createdAt.GetRawText()}}}]}""");
        (await api.Client.GetStringAsync("/orders", Cancellation)).Should().Be($"[{body}]");
    }

    [Fact]
    public async Task Order_history_and_message_are_stored()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        using var order = JsonDocument.Parse(await api.CreateOrderAsync());
        var id = order.RootElement.GetProperty("id").GetGuid();

        (await api.CountRowsAsync()).Should().Be((1, 1, 1));
        await using var command = api.Database.CreateCommand(
            """
            SELECT m.id, m.correlation_id, m.event_type, m.payload::text,
                   m.occurred_at = o.created_at AND h.occurred_at = o.created_at, h.order_id, h.status, o.status
            FROM orders.outbox_messages m, orders.orders o, orders.order_status_history h
            """);
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        await reader.ReadAsync(Cancellation);

        var messageId = reader.GetGuid(0);
        messageId.Version.Should().Be(7);
        messageId.Should().NotBe(id);
        reader.GetGuid(1).Should().Be(id);
        reader.GetString(2).Should().Be("OrderCreated");
        using var payload = JsonDocument.Parse(reader.GetString(3));
        payload.RootElement.EnumerateObject().Should().ContainSingle();
        payload.RootElement.GetProperty("orderId").GetGuid().Should().Be(id);
        reader.GetBoolean(4).Should().BeTrue("the three rows have the same instant");
        reader.GetGuid(5).Should().Be(id);
        reader.GetString(6).Should().Be("Pending");
        reader.GetString(7).Should().Be("Pending");
    }

    [Fact]
    public async Task Order_is_created_without_the_broker()
    {
        await using var api = await OrdersApi.StartAsync(postgres);

        using var health = await api.Client.GetAsync("/health/ready", Cancellation);
        await api.CreateOrderAsync();

        (await health.Content.ReadAsStringAsync(Cancellation)).Should().Contain("""{"name":"rabbitmq","status":"Degraded"}""");
        (await api.CountRowsAsync()).Should().Be((1, 1, 1));
    }

    [Fact]
    public async Task Fields_defined_by_the_server_are_ignored()
    {
        await using var api = await OrdersApi.StartAsync(postgres);

        using var response = await api.PostAsync(
            """
            {
              "id": "0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c47", "status": "Completed", "version": 9,
              "createdAt": "2000-01-01T00:00:00Z", "other": [{}],
              "customer": "a", "product": "b", "amount": 1
            }
            """);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        using var order = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        order.RootElement.GetProperty("id").GetString().Should().NotBe("0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c47");
        order.RootElement.GetProperty("status").GetString().Should().Be("Pending");
        order.RootElement.GetProperty("version").GetInt32().Should().Be(1);
        order.RootElement.GetProperty("createdAt").GetDateTime().Year.Should().NotBe(2000);
        order.RootElement.TryGetProperty("other", out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("999999999.99", "999999999.99")]
    [InlineData("0.01", "0.01")]
    [InlineData("1e2", "100.00")]
    [InlineData("10.0000000000000000000000000000000000000000", "10.00")]
    public async Task Amount_is_returned_with_two_decimal_places(string sent, string returned)
    {
        await using var api = await OrdersApi.StartAsync(postgres);

        using var response = await api.PostAsync($$"""{"customer":"a","product":"b","amount":{{sent}}}""");

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var expected = $"\"amount\":{returned},";
        (await response.Content.ReadAsStringAsync(Cancellation)).Should().Contain(expected);
        (await api.Client.GetStringAsync("/orders", Cancellation)).Should().Contain(expected);
    }

    [Fact]
    public async Task Text_at_the_limit_fits_in_the_database()
    {
        await using var api = await OrdersApi.StartAsync(postgres);

        var customer = string.Concat(Enumerable.Repeat("😀", 200));

        await api.CreateOrderAsync(customer);

        using var orders = JsonDocument.Parse(await api.Client.GetStringAsync("/orders", Cancellation));
        orders.RootElement[0].GetProperty("customer").GetString().Should().Be(customer);
    }

    public static TheoryData<string, string[]> InvalidFields => new()
    {
        { """{}""", ["customer", "product", "amount"] },
        { """{"customer":null,"product":null,"amount":null}""", ["customer", "product", "amount"] },
        { """{"customer":"","product":5,"amount":"10"}""", ["customer", "product", "amount"] },
        { """{"customer":"a\u0000b","product":"b","amount":1}""", ["customer"] },
        { """{"customer":"a","product":"\ud83d","amount":1}""", ["product"] },
        { """{"customer":"a","product":"b","amount":"10.00"}""", ["amount"] },
        { """{"customer":"a","product":"b","amount":0}""", ["amount"] },
        { """{"customer":"a","product":"b","amount":1000000000}""", ["amount"] },
        { """{"customer":"a","product":"b","amount":199.905}""", ["amount"] },
        // More digits than decimal holds: rounding would hide the last one.
        { """{"customer":"a","product":"b","amount":10.00000000000000000000000000000000000001}""", ["amount"] },
        { """{"customer":"a","product":"b","amount":1e400}""", ["amount"] },
        { """{"customer":"a","product":"b","amount":1e-99999999999}""", ["amount"] },
    };

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public async Task Invalid_fields_are_all_reported_and_nothing_is_stored(string body, string[] fields)
    {
        await using var api = await OrdersApi.StartAsync(postgres);

        using var response = await api.PostAsync(body);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        problem.RootElement.GetProperty("code").GetString().Should().Be("validation_error");
        problem.RootElement.GetProperty("errors").EnumerateObject().Select(error => error.Name)
            .Should().Equal(fields);
        (await api.CountRowsAsync()).Should().Be((0, 0, 0));
    }

    [Fact]
    public async Task Ids_follow_the_clock_of_the_application()
    {
        var clock = new FixedClock(new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero));
        await using var api = await OrdersApi.StartAsync(
            postgres, services => services.AddSingleton<TimeProvider>(clock));

        using var order = JsonDocument.Parse(await api.CreateOrderAsync());

        // The first 48 bits of a version 7 UUID are the instant, in milliseconds.
        var prefix = clock.Now.ToUnixTimeMilliseconds().ToString("x12");
        order.RootElement.GetProperty("id").GetGuid().ToString("N").Should().StartWith(prefix);
    }
}
