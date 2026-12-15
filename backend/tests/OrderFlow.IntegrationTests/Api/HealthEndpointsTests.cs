using System.Diagnostics;
using System.Net;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

namespace OrderFlow.IntegrationTests.Api;

public sealed class HealthEndpointsTests
{
    private static readonly TimeSpan ResponseLimit = TimeSpan.FromSeconds(5);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Ready_follows_the_dependencies_without_restarting_the_api()
    {
        var postgresPort = FreePort.Find();
        var rabbitMqPort = FreePort.Find();
        await using var postgres = CreatePostgres(postgresPort);
        await using var broker = new RabbitMqBuilder(TestImages.RabbitMq)
            .WithPortBinding(rabbitMqPort, RabbitMqBuilder.RabbitMqPort)
            .WithUsername(ApiFactory.Username)
            .WithPassword(ApiFactory.Password)
            .Build();
        await postgres.StartAsync(Cancellation);

        // The API starts before the broker exists.
        await using var api = new ApiFactory(postgresPort, rabbitMqPort);
        using var client = api.CreateClient();
        await AssertBrokerIsDownAsync(client);

        await broker.StartAsync(Cancellation);
        await WaitUntilHealthyAsync(client);

        // Stopped: the open connection is closed and new ones are refused.
        await broker.StopAsync(Cancellation);
        await AssertBrokerIsDownAsync(client);

        await broker.StartAsync(Cancellation);
        await WaitUntilHealthyAsync(client);

        // Frozen: the connection stays open and nothing answers.
        // The consumer only notices by the lack of heartbeats, so until then it may still say it is healthy.
        await broker.PauseAsync(Cancellation);
        await AssertBrokerIsDownAsync(client, "Degraded", "Healthy");

        await broker.UnpauseAsync(Cancellation);
        await WaitUntilHealthyAsync(client);

        await postgres.StopAsync(Cancellation);
        await AssertDatabaseIsDownAsync(client);

        await postgres.StartAsync(Cancellation);
        await WaitUntilHealthyAsync(client);

        await postgres.PauseAsync(Cancellation);
        await AssertDatabaseIsDownAsync(client);

        await postgres.UnpauseAsync(Cancellation);
        await WaitUntilHealthyAsync(client);
    }

    [Fact]
    public async Task Ready_is_degraded_in_time_when_only_the_broker_never_responds()
    {
        var postgresPort = FreePort.Find();
        await using var postgres = CreatePostgres(postgresPort);
        await postgres.StartAsync(Cancellation);
        using var broker = new SilentServer();
        await using var api = new ApiFactory(postgresPort, broker.Port);
        using var client = api.CreateClient();

        await AssertBrokerIsDownAsync(client);
    }

    [Fact]
    public async Task Ready_is_unhealthy_in_time_when_no_dependency_responds()
    {
        using var server = new SilentServer();
        await using var api = new ApiFactory(server.Port, server.Port);
        using var client = api.CreateClient();

        await AssertReadyAsync(
            client,
            HttpStatusCode.ServiceUnavailable,
            "Unhealthy",
            postgres: "Unhealthy",
            rabbitMq: "Degraded",
            notifications: "Degraded");
        await AssertLiveAsync(client);
    }

    private static PostgreSqlContainer CreatePostgres(int port) => new PostgreSqlBuilder(TestImages.Postgres)
        .WithPortBinding(port, PostgreSqlBuilder.PostgreSqlPort)
        .WithDatabase("orderflow")
        .WithUsername(ApiFactory.Username)
        .WithPassword(ApiFactory.Password)
        .Build();

    private static Task AssertBrokerIsDownAsync(HttpClient client) => AssertBrokerIsDownAsync(client, "Degraded");

    /// <param name="client">The client of the API.</param>
    /// <param name="notifications">The statuses that the consumer of notifications may have.</param>
    private static async Task AssertBrokerIsDownAsync(HttpClient client, params string[] notifications)
    {
        await AssertReadyAsync(
            client, HttpStatusCode.OK, "Degraded", postgres: "Healthy", rabbitMq: "Degraded", notifications);
        await AssertLiveAsync(client);
    }

    private static async Task AssertDatabaseIsDownAsync(HttpClient client)
    {
        await AssertReadyAsync(
            client,
            HttpStatusCode.ServiceUnavailable,
            "Unhealthy",
            postgres: "Unhealthy",
            rabbitMq: "Healthy",
            notifications: "Healthy");
        await AssertLiveAsync(client);
    }

    private static async Task AssertReadyAsync(
        HttpClient client,
        HttpStatusCode code,
        string overall,
        string postgres,
        string rabbitMq,
        params string[] notifications)
    {
        var (status, body, elapsed) = await GetAsync(client, "/health/ready");

        // Comparing the whole body also proves that no exception, address or credential is in it.
        body.Should().BeOneOf(notifications.Select(consumer => ReadyBody(overall, postgres, rabbitMq, consumer)));
        status.Should().Be(code);
        elapsed.Should().BeLessThan(ResponseLimit);
    }

    private static async Task AssertLiveAsync(HttpClient client)
    {
        var (status, body, elapsed) = await GetAsync(client, "/health/live");

        status.Should().Be(HttpStatusCode.OK);
        body.Should().Be("""{"status":"Healthy","checks":[]}""");
        elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1));
    }

    // The status code is not enough here: a degraded API also answers 200.
    private static async Task WaitUntilHealthyAsync(HttpClient client)
    {
        var healthy = (HttpStatusCode.OK, ReadyBody("Healthy", "Healthy", "Healthy", "Healthy"));
        var waiting = Stopwatch.StartNew();
        while (true)
        {
            var (status, body, _) = await GetAsync(client, "/health/ready");
            if ((status, body) == healthy)
            {
                return;
            }

            waiting.Elapsed.Should().BeLessThan(
                TimeSpan.FromSeconds(60), "the API must recover by itself, but answered {0}", body);
            await Task.Delay(TimeSpan.FromMilliseconds(250), Cancellation);
        }
    }

    private static string ReadyBody(string overall, string postgres, string rabbitMq, string notifications) =>
        $$"""{"status":"{{overall}}","checks":[{"name":"postgres","status":"{{postgres}}"},{"name":"rabbitmq","status":"{{rabbitMq}}"},{"name":"order-notifications","status":"{{notifications}}"}]}""";

    private static async Task<(HttpStatusCode Status, string Body, TimeSpan Elapsed)> GetAsync(
        HttpClient client,
        string path)
    {
        var elapsed = Stopwatch.StartNew();
        using var response = await client.GetAsync(path, Cancellation);
        var body = await response.Content.ReadAsStringAsync(Cancellation);
        return (response.StatusCode, body, elapsed.Elapsed);
    }
}
