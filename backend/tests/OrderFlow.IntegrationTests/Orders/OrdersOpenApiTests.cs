using System.Text.Json;
using System.Text.Json.Nodes;

namespace OrderFlow.IntegrationTests.Orders;

public sealed class OrdersOpenApiTests(PostgresServer postgres)
{
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("post", "/orders", "201,400,401,415,500")]
    [InlineData("get", "/orders", "200,401,500")]
    [InlineData("get", "/orders/{id}", "200,400,401,404,500")]
    [InlineData("get", "/assistant", "200,401,500")]
    [InlineData("post", "/assistant/questions", "200,400,401,415,429,500,502,503,504")]
    [InlineData("post", "/auth/register", "201,400,409,415,500")]
    [InlineData("post", "/auth/login", "200,400,401,415,429,500")]
    [InlineData("post", "/auth/refresh", "200,401,409,500")]
    [InlineData("post", "/auth/logout", "204,500")]
    public async Task Each_endpoint_documents_the_statuses_it_returns(string method, string path, string statuses)
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        var document = await ReadDocumentAsync(api);

        var operation = document["paths"]![path]![method]!;
        var responses = operation["responses"]!.AsObject();

        (operation["security"] is not null).Should().Be(
            !path.StartsWith("/auth/", StringComparison.Ordinal), "only the authentication is public");
        responses.Select(response => response.Key).Order().Should().Equal(statuses.Split(','));
        foreach (var (status, response) in responses.Where(item => item.Key != "204"))
        {
            response!["content"]!.AsObject().Select(content => content.Key).Should().Equal(
                status[0] == '2' ? "application/json" : "application/problem+json");
        }
    }

    [Fact]
    public async Task Documented_fields_are_those_of_the_real_responses()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        var document = await ReadDocumentAsync(api);

        var created = JsonNode.Parse(await api.CreateOrderAsync())!;
        var list = JsonNode.Parse(await api.Client.GetStringAsync("/orders", Cancellation))!;
        var details = JsonNode.Parse(
            await api.Client.GetStringAsync($"/orders/{created["id"]}", Cancellation))!;
        using var refused = await api.PostAsync("{}");
        var invalid = JsonNode.Parse(await refused.Content.ReadAsStringAsync(Cancellation))!;

        AssertMatches(document, ResponseSchema(document, "post", "/orders", "201"), created);
        AssertMatches(document, ResponseSchema(document, "get", "/orders", "200"), list);
        AssertMatches(document, ResponseSchema(document, "get", "/orders/{id}", "200"), details);
        // ProblemDetails has optional fields, so only here a documented field may be absent.
        AssertMatches(document, ResponseSchema(document, "post", "/orders", "400"), invalid, allowAbsent: true);
    }

    [Fact]
    public async Task Formats_and_statuses_are_documented()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        var document = await ReadDocumentAsync(api);

        var order = Resolve(document, ResponseSchema(document, "post", "/orders", "201"))["properties"]!;

        order["id"]!["format"]!.GetValue<string>().Should().Be("uuid");
        order["createdAt"]!["format"]!.GetValue<string>().Should().Be("date-time");
        TextsOf(Resolve(document, order["status"]!)["enum"]!).Should().Equal("Pending", "Processing", "Completed");
    }

    [Fact]
    public async Task Request_documents_the_rules_and_an_example_that_works()
    {
        await using var api = await OrdersApi.StartAsync(postgres);
        var document = await ReadDocumentAsync(api);

        var body = document["paths"]!["/orders"]!["post"]!["requestBody"]!;
        var schema = Resolve(document, body["content"]!["application/json"]!["schema"]!);

        body["required"]!.GetValue<bool>().Should().BeTrue();
        TextsOf(schema["required"]!).Should().BeEquivalentTo("customer", "product", "amount");
        schema["properties"]!.AsObject().Select(property => property.Key)
            .Should().Equal("customer", "product", "amount");
        foreach (var name in new[] { "customer", "product" })
        {
            var text = schema["properties"]![name]!;
            text["type"]!.GetValue<string>().Should().Be("string");
            text["minLength"]!.GetValue<int>().Should().Be(1);
            text["maxLength"]!.GetValue<int>().Should().Be(200);
        }

        var amount = schema["properties"]!["amount"]!;
        amount["type"]!.GetValue<string>().Should().Be("number");
        amount["exclusiveMinimum"]!.GetValue<decimal>().Should().Be(0);
        amount["maximum"]!.GetValue<decimal>().Should().Be(999_999_999.99m);

        using var response = await api.PostAsync(schema["examples"]![0]!.ToJsonString());
        ((int)response.StatusCode).Should().Be(201);
    }

    private static async Task<JsonNode> ReadDocumentAsync(OrdersApi api) =>
        JsonNode.Parse(await api.Client.GetStringAsync("/openapi/v1.json", Cancellation))!;

    private static JsonNode ResponseSchema(JsonNode document, string method, string path, string status) =>
        document["paths"]![path]![method]!["responses"]![status]!["content"]!.AsObject().Single().Value!["schema"]!;

    private static JsonNode Resolve(JsonNode document, JsonNode schema) =>
        schema["$ref"] is { } reference
            ? document["components"]!["schemas"]![reference.GetValue<string>().Split('/')[^1]]!
            : schema;

    private static List<string> TextsOf(JsonNode array) =>
        [.. array.AsArray().Select(item => item!.GetValue<string>())];

    /// <summary>Compares the names and types of a real response with those of its schema.</summary>
    private static void AssertMatches(JsonNode document, JsonNode schema, JsonNode value, bool allowAbsent = false)
    {
        schema = Resolve(document, schema);
        var path = value.GetPath();
        if (schema["enum"] is { } options)
        {
            TextsOf(options).Should().Contain(value.GetValue<string>(), "of {0}", path);
            return;
        }

        var types = schema["type"] is JsonArray several ? TextsOf(several) : [schema["type"]!.GetValue<string>()];
        // The only type: the generator would also list "string" for numbers accepted between quotes.
        types.Where(type => !allowAbsent || type != "null").Should().Equal([TypeOf(value)], "of {0}", path);

        if (value is JsonArray items)
        {
            items.Should().NotBeEmpty("{0} must have something to compare", path);
            foreach (var item in items)
            {
                AssertMatches(document, schema["items"]!, item!, allowAbsent);
            }
        }
        else if (value is JsonObject fields && schema["properties"] is JsonObject properties)
        {
            var documented = properties.Select(property => property.Key).ToList();
            var real = fields.Select(field => field.Key).ToList();
            var required = TextsOf(schema["required"]!);
            real.Should().BeSubsetOf(documented, "of {0}", path);
            required.Should().BeSubsetOf(real, "of {0}", path);
            if (!allowAbsent)
            {
                required.Should().BeEquivalentTo(documented, "every field of {0} is always present", path);
            }

            foreach (var (name, field) in fields)
            {
                AssertMatches(document, properties[name]!, field!, allowAbsent);
            }
        }
        else if (value is JsonObject map)
        {
            foreach (var (_, entry) in map)
            {
                AssertMatches(document, schema["additionalProperties"]!, entry!, allowAbsent);
            }
        }
    }

    private static string TypeOf(JsonNode value) => value.GetValueKind() switch
    {
        JsonValueKind.Object => "object",
        JsonValueKind.Array => "array",
        JsonValueKind.String => "string",
        // The amount always has a decimal point, even when it is a whole number.
        JsonValueKind.Number => value.ToJsonString().Contains('.') ? "number" : "integer",
        var other => throw new InvalidOperationException($"Unexpected {other}."),
    };
}
