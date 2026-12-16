using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using OrderFlow.IntegrationTests.Auth;

namespace OrderFlow.IntegrationTests.Realtime;

/// <summary>The real SignalR client, which connects as the browser does: only by WebSocket, without negotiation.</summary>
internal sealed class HubClient : IAsyncDisposable
{
    public const string Path = "/hubs/orders";

    /// <summary>With the token in the query, which is the only way that a browser has.</summary>
    public static readonly string AuthenticatedPath = PathWith(TestTokens.Valid);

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

    public static string PathWith(string token) => $"{Path}?access_token={token}";

    /// <summary>From the oldest to the newest.</summary>
    public IReadOnlyCollection<Notification> Received => _received;

    /// <param name="api">A client of the API, which knows its address.</param>
    /// <param name="received">Code of the test that runs when a notification arrives.</param>
    /// <param name="token">By default, one that does not expire during the test.</param>
    public static async Task<HubClient> ConnectAsync(
        HttpClient api,
        Func<Notification, Task>? received = null,
        string? token = null)
    {
        var client = new HubClient(
            new HubConnectionBuilder()
                .WithUrl(new Uri(api.BaseAddress!, PathWith(token ?? TestTokens.Valid)), options =>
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
