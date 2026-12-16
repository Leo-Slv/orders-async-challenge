using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;

namespace OrderFlow.IntegrationTests.Realtime;

/// <summary>The real SignalR client, which connects as the browser does: only by WebSocket, without negotiation.</summary>
internal sealed class HubClient : IAsyncDisposable
{
    public const string Path = "/hubs/orders";

    private readonly ConcurrentQueue<Notification> _received = new();

    private HubClient(HubConnection connection, Func<Notification, Task>? received)
    {
        Connection = connection;
        connection.On<Notification>("OrderStatusChanged", async notification =>
        {
            if (received is not null)
            {
                await received(notification);
            }

            _received.Enqueue(notification);
        });
    }

    public HubConnection Connection { get; }

    /// <summary>From the oldest to the newest.</summary>
    public IReadOnlyCollection<Notification> Received => _received;

    /// <param name="api">A client of the API, which knows its address.</param>
    /// <param name="received">Code of the test that runs when a notification arrives.</param>
    public static async Task<HubClient> ConnectAsync(HttpClient api, Func<Notification, Task>? received = null)
    {
        var client = new HubClient(
            new HubConnectionBuilder()
                .WithUrl(new Uri(api.BaseAddress!, Path), options =>
                {
                    options.Transports = HttpTransportType.WebSockets;
                    options.SkipNegotiation = true;
                })
                .Build(),
            received);
        await client.Connection.StartAsync(TestContext.Current.CancellationToken);

        return client;
    }

    /// <summary>Waits for the two changes of an order, in any order, and fails if there is any other.</summary>
    public async Task AssertNotifiedAsync(Guid orderId)
    {
        await Eventually.TrueAsync(
            () => Task.FromResult(VersionsOf(orderId).Length >= 2), "both changes must be notified");
        VersionsOf(orderId).Should().BeEquivalentTo([2, 3]);
    }

    public ValueTask DisposeAsync() => Connection.DisposeAsync();

    private int[] VersionsOf(Guid orderId) =>
        [.. _received.Where(notification => notification.OrderId == orderId).Select(item => item.Version)];

    internal sealed record Notification(Guid OrderId, int Version);
}
