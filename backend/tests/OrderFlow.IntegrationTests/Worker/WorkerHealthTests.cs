using System.Diagnostics;
using System.Net;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

namespace OrderFlow.IntegrationTests.Worker;

public sealed class WorkerHealthTests
{
    private static readonly TimeSpan ResponseLimit = TimeSpan.FromSeconds(5);

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Ready_follows_the_dependencies_without_restarting_the_worker()
    {
        var postgresPort = FreePort.Find();
        var rabbitMqPort = FreePort.Find();
        await using var postgres = new PostgreSqlBuilder(TestImages.Postgres)
            .WithPortBinding(postgresPort, PostgreSqlBuilder.PostgreSqlPort)
            .WithDatabase("orderflow")
            .WithUsername(WorkerFactory.Username)
            .WithPassword(WorkerFactory.Password)
            .Build();
        await using var broker = new RabbitMqBuilder(TestImages.RabbitMq)
            .WithPortBinding(rabbitMqPort, RabbitMqBuilder.RabbitMqPort)
            .WithUsername(WorkerFactory.Username)
            .WithPassword(WorkerFactory.Password)
            .Build();
        await postgres.StartAsync(Cancellation);

        // The worker starts before the broker exists.
        await using var worker = new WorkerFactory(postgresPort, rabbitMqPort);
        using var client = worker.CreateClient();
        await AssertReadyAsync(client, postgres: "Healthy", rabbitMq: "Unhealthy");
        await AssertLiveAsync(client);

        await broker.StartAsync(Cancellation);
        await WaitUntilReadyAsync(client);

        // Stopped: the open connection is closed and new ones are refused.
        await broker.StopAsync(Cancellation);
        await AssertReadyAsync(client, postgres: "Healthy", rabbitMq: "Unhealthy");
        await AssertLiveAsync(client);

        await broker.StartAsync(Cancellation);
        await WaitUntilReadyAsync(client);

        // Frozen: the connection stays open and nothing answers.
        await broker.PauseAsync(Cancellation);
        await AssertReadyAsync(client, postgres: "Healthy", rabbitMq: "Unhealthy");
        await AssertLiveAsync(client);

        await broker.UnpauseAsync(Cancellation);
        await WaitUntilReadyAsync(client);

        await postgres.StopAsync(Cancellation);
        await AssertReadyAsync(client, postgres: "Unhealthy", rabbitMq: "Healthy");
        await AssertLiveAsync(client);

        await postgres.StartAsync(Cancellation);
        await WaitUntilReadyAsync(client);
    }

    [Fact]
    public async Task Ready_answers_in_time_when_no_dependency_responds()
    {
        using var server = new SilentServer();
        await using var worker = new WorkerFactory(server.Port, server.Port);
        using var client = worker.CreateClient();

        await AssertReadyAsync(client, postgres: "Unhealthy", rabbitMq: "Unhealthy");
        await AssertLiveAsync(client);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/health")]
    [InlineData("/openapi/v1.json")]
    public async Task Nothing_else_is_exposed(string path)
    {
        await using var worker = new WorkerFactory(postgresPort: 1, rabbitMqPort: 1);
        using var client = worker.CreateClient();

        (await GetAsync(client, path)).Status.Should().Be(HttpStatusCode.NotFound);
    }

    // Comparing the whole body also proves that no exception, address or credential is in it.
    private static async Task AssertReadyAsync(HttpClient client, string postgres, string rabbitMq)
    {
        var (status, body, elapsed) = await GetAsync(client, "/health/ready");

        status.Should().Be(HttpStatusCode.ServiceUnavailable);
        body.Should().Be(
            $$"""{"status":"Unhealthy","checks":[{"name":"postgres","status":"{{postgres}}"},{"name":"rabbitmq","status":"{{rabbitMq}}"}]}""");
        elapsed.Should().BeLessThan(ResponseLimit);
    }

    private static async Task AssertLiveAsync(HttpClient client)
    {
        var (status, body, elapsed) = await GetAsync(client, "/health/live");

        status.Should().Be(HttpStatusCode.OK);
        body.Should().Be("""{"status":"Healthy","checks":[]}""");
        elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1));
    }

    private static async Task WaitUntilReadyAsync(HttpClient client)
    {
        var waiting = Stopwatch.StartNew();
        while ((await GetAsync(client, "/health/ready")).Status != HttpStatusCode.OK)
        {
            waiting.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(60), "the worker must recover by itself");
            await Task.Delay(TimeSpan.FromMilliseconds(250), Cancellation);
        }
    }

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
