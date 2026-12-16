using System.Net;

namespace OrderFlow.IntegrationTests.Api;

public sealed class ApiStartupTests
{
    [Theory]
    [InlineData("", "is missing")]
    [InlineData("Host=db;Database=orderflow;Password=left;right-part", "is not a valid PostgreSQL connection string")]
    [InlineData("Host=db;Database=orderflow;Port=right-part", "is not a valid PostgreSQL connection string")]
    [InlineData("Username=right-part", "must define Host and Database")]
    public async Task Startup_fails_naming_the_database_setting_but_not_its_value(
        string connectionString,
        string problem)
    {
        var exception = await FailToStartAsync("ConnectionStrings:OrderFlow", connectionString);

        exception.Message.Should().Be(
            $"ConnectionStrings:OrderFlow {problem}. Set the ConnectionStrings__OrderFlow environment variable.");
        exception.ToString().Should().NotContain("right-part");
    }

    // One setting is enough to prove that the API validates them; the unit tests cover the rules.
    [Fact]
    public async Task Startup_fails_naming_the_missing_broker_setting()
    {
        var exception = await FailToStartAsync("RabbitMq:Host", "");

        exception.Message.Should().Be(
            "RabbitMq:Host is missing. Set the RabbitMq__Host environment variable.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("right-part-with-31-bytes-------")]
    public async Task Startup_fails_naming_the_signing_key_when_it_is_missing_or_short(string key)
    {
        var exception = await FailToStartAsync("Jwt:SigningKey", key);

        exception.Message.Should().Be(
            "Jwt:SigningKey must have at least 32 bytes. Set the Jwt__SigningKey environment variable.");
        exception.ToString().Should().NotContain("right-part");
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("61")]
    [InlineData("1.5")]
    [InlineData("fifteen")]
    public async Task Startup_fails_naming_the_lifetime_of_the_tokens_when_it_is_invalid(string minutes)
    {
        var exception = await FailToStartAsync("Jwt:LifetimeMinutes", minutes);

        exception.Message.Should().Be(
            "Jwt:LifetimeMinutes must be a whole number from 1 to 60. "
            + "Set the Jwt__LifetimeMinutes environment variable.");
    }

    [Theory]
    [InlineData("jaeger:4317")]
    [InlineData("not an address")]
    public async Task Startup_fails_naming_the_tracing_setting_when_it_is_invalid(string endpoint)
    {
        var exception = await FailToStartAsync("OTEL_EXPORTER_OTLP_ENDPOINT", endpoint);

        exception.Message.Should().Be("OTEL_EXPORTER_OTLP_ENDPOINT must be an absolute HTTP address, or empty.");
    }

    [Theory]
    [InlineData("/openapi/v1.json", "application/json", "\"openapi\"")]
    [InlineData("/scalar", "text/html", "openapi/v1.json")]
    public async Task Documentation_is_available_in_production(string path, string mediaType, string content)
    {
        await using var api = new ApiFactory(postgresPort: 1, rabbitMqPort: 1);
        using var client = api.CreateClient();

        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be(mediaType);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Contain(content);
    }

    [Theory]
    [InlineData("\"showDeveloperTools\":\"never\"")]
    [InlineData("\"hideClientButton\":true")]
    [InlineData("\"agent\":{\"disabled\":true}")]
    [InlineData("\"telemetry\":false")]
    public async Task Documentation_page_is_configured_without_the_extra_tools_of_Scalar(string setting)
    {
        await using var api = new ApiFactory(postgresPort: 1, rabbitMqPort: 1);
        using var client = api.CreateClient();

        var page = await client.GetStringAsync("/scalar", TestContext.Current.CancellationToken);

        page.Should().Contain(setting);
    }

    private static async Task<InvalidOperationException> FailToStartAsync(string setting, string value)
    {
        await using var api = new ApiFactory(postgresPort: 1, rabbitMqPort: 1, (setting, value));

        var start = () => api.CreateClient();

        return start.Should().Throw<InvalidOperationException>().Which;
    }
}
