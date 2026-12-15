using System.Diagnostics;
using System.Net;
using Microsoft.EntityFrameworkCore;
using OrderFlow.IntegrationTests.Orders;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

namespace OrderFlow.IntegrationTests.Worker;

public sealed class WorkerHealthTests
{
    private static readonly TimeSpan ResponseLimit = TimeSpan.FromSeconds(5);

    // With heartbeats of 15 seconds, the client takes about a minute to give up a frozen broker.
    private static readonly TimeSpan ChangeLimit = TimeSpan.FromMinutes(2);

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
        await using (var context = PostgresServer.CreateContext(postgres.GetConnectionString()))
        {
            await context.Database.MigrateAsync(Cancellation);
        }

        // The worker starts before the broker exists.
        await using var worker = new WorkerFactory(postgresPort, rabbitMqPort);
        using var client = worker.CreateClient();
        await WaitUntilBrokerIsDownAsync(client);
        await AssertLiveAsync(client);

        await broker.StartAsync(Cancellation);
        await WaitUntilAsync(client, "Healthy", "Healthy", "Healthy", "Healthy");

        // Stopped: the open connection is closed and new ones are refused.
        await broker.StopAsync(Cancellation);
        await WaitUntilBrokerIsDownAsync(client);
        await AssertLiveAsync(client);

        await broker.StartAsync(Cancellation);
        await WaitUntilAsync(client, "Healthy", "Healthy", "Healthy", "Healthy");

        // Frozen: nothing answers, and only the lack of heartbeats shows that the connection is lost.
        await broker.PauseAsync(Cancellation);
        await WaitUntilBrokerIsDownAsync(client);
        await AssertLiveAsync(client);

        await broker.UnpauseAsync(Cancellation);
        await WaitUntilAsync(client, "Healthy", "Healthy", "Healthy", "Healthy");

        await postgres.StopAsync(Cancellation);
        await WaitUntilAsync(
            client, postgres: "Unhealthy", rabbitMq: "Healthy", consumer: "Healthy", relay: "Unhealthy");
        await AssertLiveAsync(client);

        await postgres.StartAsync(Cancellation);
        await WaitUntilAsync(client, "Healthy", "Healthy", "Healthy", "Healthy");
    }

    [Fact]
    public async Task Ready_answers_in_time_when_no_dependency_responds()
    {
        using var server = new SilentServer();
        await using var worker = new WorkerFactory(server.Port, server.Port);
        using var client = worker.CreateClient();

        var (status, body, elapsed) = await GetAsync(client, "/health/ready");

        status.Should().Be(HttpStatusCode.ServiceUnavailable);
        body.Should().Be(ReadyBody("Unhealthy", "Unhealthy", "Unhealthy", "Unhealthy"));
        elapsed.Should().BeLessThan(ResponseLimit);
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

    private static Task WaitUntilBrokerIsDownAsync(HttpClient client) => WaitUntilAsync(
        client, postgres: "Healthy", rabbitMq: "Unhealthy", consumer: "Unhealthy", relay: "Unhealthy");

    private static async Task AssertLiveAsync(HttpClient client)
    {
        var (status, body, elapsed) = await GetAsync(client, "/health/live");

        status.Should().Be(HttpStatusCode.OK);
        body.Should().Be("""{"status":"Healthy","checks":[]}""");
        elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1));
    }

    // Comparing the whole body also proves that no exception, address or credential is in it.
    private static async Task WaitUntilAsync(
        HttpClient client,
        string postgres,
        string rabbitMq,
        string consumer,
        string relay)
    {
        var expected = ReadyBody(postgres, rabbitMq, consumer, relay);
        var waiting = Stopwatch.StartNew();
        while (true)
        {
            var (status, body, elapsed) = await GetAsync(client, "/health/ready");
            elapsed.Should().BeLessThan(ResponseLimit);
            status.Should().Be(
                body.Contains("Unhealthy") ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK);
            if (body == expected)
            {
                return;
            }

            waiting.Elapsed.Should().BeLessThan(
                ChangeLimit, "the worker must notice by itself, but answered {0}", body);
            await Task.Delay(TimeSpan.FromMilliseconds(250), Cancellation);
        }
    }

    private static string ReadyBody(string postgres, string rabbitMq, string consumer, string relay)
    {
        var overall = new[] { postgres, rabbitMq, consumer, relay }.All(status => status == "Healthy")
            ? "Healthy"
            : "Unhealthy";

        return $$"""{"status":"{{overall}}","checks":[{"name":"postgres","status":"{{postgres}}"},{"name":"rabbitmq","status":"{{rabbitMq}}"},{"name":"order-consumer","status":"{{consumer}}"},{"name":"outbox-relay","status":"{{relay}}"}]}""";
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
