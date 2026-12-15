using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using OrderFlow.IntegrationTests.Messaging;
using OrderFlow.IntegrationTests.Worker;
using RabbitMQ.Client;
using Testcontainers.RabbitMq;

[assembly: AssemblyFixture(typeof(RabbitMqServer))]

namespace OrderFlow.IntegrationTests.Messaging;

/// <summary>One broker for the tests that do not stop it, where each one gets a virtual host of its own.</summary>
public sealed class RabbitMqServer : IAsyncLifetime
{
    private const int ManagementPort = 15672;

    private readonly RabbitMqContainer _container = new RabbitMqBuilder(TestImages.RabbitMq)
        .WithPortBinding(ManagementPort, assignRandomHostPort: true)
        .WithUsername(WorkerFactory.Username)
        .WithPassword(WorkerFactory.Password)
        .Build();

    private readonly HttpClient _management = new();

    public int Port => _container.GetMappedPublicPort(RabbitMqBuilder.RabbitMqPort);

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        _management.BaseAddress = new Uri($"http://127.0.0.1:{_container.GetMappedPublicPort(ManagementPort)}/api/");
        _management.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{WorkerFactory.Username}:{WorkerFactory.Password}")));
        await Eventually.TrueAsync(ManagementAnswersAsync, "the management API must start");
    }

    public async ValueTask DisposeAsync()
    {
        _management.Dispose();
        await _container.DisposeAsync();
    }

    public async Task<string> CreateVirtualHostAsync()
    {
        var name = $"test-{Guid.NewGuid():N}";
        await PutAsync($"vhosts/{name}", new { });
        await PutAsync(
            $"permissions/{name}/{WorkerFactory.Username}", new { configure = ".*", write = ".*", read = ".*" });

        return name;
    }

    /// <summary>A connection that does not go through the code being tested.</summary>
    public static Task<IConnection> ConnectAsync(int port, string virtualHost) => new ConnectionFactory
    {
        HostName = "127.0.0.1",
        Port = port,
        VirtualHost = virtualHost,
        UserName = WorkerFactory.Username,
        Password = WorkerFactory.Password,
        AutomaticRecoveryEnabled = false,
    }.CreateConnectionAsync(TestContext.Current.CancellationToken);

    private async Task PutAsync(string path, object body)
    {
        using var response = await _management.PutAsJsonAsync(path, body, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
    }

    private async Task<bool> ManagementAnswersAsync()
    {
        try
        {
            using var response = await _management.GetAsync("overview");
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }
}
