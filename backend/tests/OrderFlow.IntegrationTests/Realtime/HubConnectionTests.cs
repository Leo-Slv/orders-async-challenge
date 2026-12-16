using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using OrderFlow.IntegrationTests.Api;

namespace OrderFlow.IntegrationTests.Realtime;

/// <summary>Who can connect to the hub and how, with real WebSockets. Neither the database nor the broker is needed.</summary>
public sealed class HubConnectionTests
{
    private const string WebOrigin = "http://localhost:3000";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(WebOrigin, WebOrigin, HttpStatusCode.SwitchingProtocols)]
    [InlineData(WebOrigin, "http://localhost:3001", HttpStatusCode.Forbidden)]
    [InlineData(WebOrigin, null, HttpStatusCode.SwitchingProtocols)]
    [InlineData("", WebOrigin, HttpStatusCode.Forbidden)]
    [InlineData("", null, HttpStatusCode.SwitchingProtocols)]
    public async Task Only_the_configured_origin_and_clients_without_origin_connect(
        string setting,
        string? origin,
        HttpStatusCode expected)
    {
        await using var api = CreateApi(setting);
        using var client = api.CreateClient();
        using var socket = new ClientWebSocket();
        socket.Options.CollectHttpResponseDetails = true;
        if (origin is not null)
        {
            socket.Options.SetRequestHeader("Origin", origin);
        }

        var connecting = () => socket.ConnectAsync(HubAddress(client), Cancellation);

        if (expected == HttpStatusCode.SwitchingProtocols)
        {
            await connecting.Should().NotThrowAsync();
        }
        else
        {
            await connecting.Should().ThrowAsync<WebSocketException>();
        }

        socket.HttpStatusCode.Should().Be(expected);
    }

    /// <summary>Asks the API where its hubs are, so it also fails for one mapped out of the protected path.</summary>
    [Fact]
    public async Task Every_address_of_the_hubs_refuses_other_origins()
    {
        await using var api = CreateApi(WebOrigin);
        using var client = api.CreateClient();
        var addresses = api.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<HubMetadata>() is not null)
            .Select(endpoint => endpoint.RoutePattern.RawText!)
            .ToList();

        addresses.Should().Contain(HubClient.Path);
        foreach (var address in addresses)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, address);
            request.Headers.Add("Origin", "http://localhost:3001");
            using var response = await client.SendAsync(request, Cancellation);
            response.StatusCode.Should().Be(HttpStatusCode.Forbidden, "{0} must be protected", address);
        }
    }

    [Theory]
    [InlineData(HttpTransportType.ServerSentEvents, "text/event-stream")]
    [InlineData(HttpTransportType.LongPolling, "*/*")]
    public async Task Only_websocket_is_accepted(HttpTransportType transport, string accept)
    {
        await using var api = CreateApi(WebOrigin);
        using var client = api.CreateClient();
        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(client.BaseAddress!, HubClient.AuthenticatedPath), transport)
            .Build();

        var connecting = () => connection.StartAsync(Cancellation);

        await connecting.Should().ThrowAsync<Exception>();

        // And also for a client that ignores what the negotiation offers.
        using var negotiation = await client.PostAsync(
            $"{HubClient.Path}/negotiate?negotiateVersion=1", content: null, Cancellation);
        using var offer = JsonDocument.Parse(await negotiation.Content.ReadAsStringAsync(Cancellation));
        offer.RootElement.GetProperty("availableTransports").EnumerateArray()
            .Select(item => item.GetProperty("transport").GetString()).Should().Equal("WebSockets");
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{HubClient.Path}?id={offer.RootElement.GetProperty("connectionToken").GetString()}");
        request.Headers.Accept.Add(MediaTypeWithQualityHeaderValue.Parse(accept));
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Cancellation);
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>The browser gives up after 15 seconds of silence, which is how often the hub speaks by default.</summary>
    [Fact]
    public async Task Hub_never_stays_silent_for_long()
    {
        await using var api = CreateApi(WebOrigin);
        using var client = api.CreateClient();
        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(HubAddress(client), Cancellation);
        await socket.SendAsync(
            Encoding.UTF8.GetBytes("{\"protocol\":\"json\",\"version\":1}\u001e"),
            WebSocketMessageType.Text,
            endOfMessage: true,
            Cancellation);

        var connected = Stopwatch.StartNew();
        var buffer = new byte[1024];
        while (connected.Elapsed < TimeSpan.FromSeconds(12))
        {
            var silence = Stopwatch.StartNew();
            await socket.ReceiveAsync(buffer, Cancellation);
            silence.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
        }
    }

    private static Uri HubAddress(HttpClient client) =>
        new UriBuilder(new Uri(client.BaseAddress!, HubClient.AuthenticatedPath)) { Scheme = "ws" }.Uri;

    private static ApiFactory CreateApi(string webOrigin)
    {
        var api = new ApiFactory(postgresPort: 1, rabbitMqPort: 1, ("Cors:WebOrigin", webOrigin));
        // The server of the tests has no real sockets.
        api.UseKestrel(port: 0);

        return api;
    }
}
