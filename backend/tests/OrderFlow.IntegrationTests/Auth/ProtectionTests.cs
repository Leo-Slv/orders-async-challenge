using System.Net;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OrderFlow.IntegrationTests.Api;
using OrderFlow.IntegrationTests.Realtime;

namespace OrderFlow.IntegrationTests.Auth;

/// <summary>What each address answers to who has no valid token. Neither the database nor the broker is needed.</summary>
public sealed class ProtectionTests
{
    private const string Unauthenticated =
        """{"title":"É preciso entrar para acessar este endereço.","status":401,"code":"unauthenticated"}""";

    private static readonly DateTime Future = DateTime.UtcNow.AddHours(1);

    private static readonly Dictionary<string, string?> Refused = new()
    {
        ["none"] = null,
        ["malformed"] = "not a token",
        ["expired"] = TestTokens.Create(DateTime.UtcNow.AddSeconds(-1)),
        ["of another key"] = TestTokens.Create(Future, key: "a-key-that-the-api-does-not-know-0"),
        ["of another issuer"] = TestTokens.Create(Future, issuer: "someone-else"),
        ["for another audience"] = TestTokens.Create(Future, audience: "someone-else"),
        ["unsigned"] = TestTokens.CreateUnsigned(),
        ["tampered"] = TestTokens.Valid[..^4] + (TestTokens.Valid.EndsWith("AAAA") ? "BBBB" : "AAAA"),
    };

    public static TheoryData<string> RefusedNames => [.. Refused.Keys];

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(RefusedNames))]
    public async Task Protected_addresses_refuse_the_token(string name)
    {
        await using var api = CreateApi();
        using var client = api.CreateAnonymousClient();
        if (Refused[name] is { } token)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        foreach (var (method, path) in new[]
        {
            ("GET", "/orders"),
            ("POST", "/orders"),
            ("GET", $"/orders/{Guid.NewGuid()}"),
            ("GET", "/assistant"),
            ("POST", "/assistant/questions"),
        })
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path);
            if (method == "POST")
            {
                request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
            }

            using var response = await client.SendAsync(request, Cancellation);

            response.StatusCode.Should().Be(HttpStatusCode.Unauthorized, "of {0} {1}", method, path);
            (await response.Content.ReadAsStringAsync(Cancellation)).Should().Be(Unauthenticated);
            response.Headers.WwwAuthenticate.ToString().Should().Be("Bearer", "it must not tell the reason");
        }

        (await ConnectAsync(client, name == "none" ? HubClient.Path : HubClient.PathWith(Refused[name]!)))
            .Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Token_in_the_query_works_only_in_the_hub()
    {
        await using var api = CreateApi();
        using var client = api.CreateAnonymousClient();

        (await ConnectAsync(client, HubClient.AuthenticatedPath)).Should().Be(HttpStatusCode.SwitchingProtocols);
        using var response = await client.GetAsync($"/assistant?access_token={TestTokens.Valid}", Cancellation);
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>Asks the API for all its endpoints, so a new one cannot become public by accident.</summary>
    [Fact]
    public async Task Only_these_addresses_are_public()
    {
        await using var api = CreateApi();
        using var client = api.CreateAnonymousClient();

        var publicAddresses = api.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
                || endpoint.Metadata.GetMetadata<IAuthorizeData>() is null)
            .Select(endpoint => "/" + endpoint.RoutePattern.RawText!.TrimStart('/'))
            .Where(address => !address.StartsWith("/scalar", StringComparison.Ordinal))
            .Distinct();

        publicAddresses.Should().BeEquivalentTo(
            "/auth/register",
            "/auth/login",
            "/auth/refresh",
            "/auth/logout",
            "/health/live",
            "/health/ready",
            "/openapi/{documentName}.json");
    }

    [Theory]
    [InlineData("/health/live", HttpStatusCode.OK)]
    [InlineData("/scalar", HttpStatusCode.OK)]
    [InlineData("/openapi/v1.json", HttpStatusCode.OK)]
    [InlineData("/unknown", HttpStatusCode.NotFound)]
    public async Task Public_addresses_answer_without_a_token(string path, HttpStatusCode expected)
    {
        await using var api = CreateApi();
        using var client = api.CreateAnonymousClient();

        using var response = await client.GetAsync(path, Cancellation);

        response.StatusCode.Should().Be(expected);
    }

    [Fact]
    public async Task Connection_to_the_hub_ends_with_its_token()
    {
        await using var api = CreateApi();
        using var client = api.CreateAnonymousClient();
        var expires = DateTime.UtcNow.AddSeconds(4);
        await using var lasting = await HubClient.ConnectAsync(client);
        await using var ending = await HubClient.ConnectAsync(client, token: TestTokens.Create(expires));
        var closed = new TaskCompletionSource<DateTime>();
        ending.Connection.Closed += _ =>
        {
            closed.TrySetResult(DateTime.UtcNow);
            return Task.CompletedTask;
        };

        var closedAt = await closed.Task.WaitAsync(TimeSpan.FromSeconds(30), Cancellation);

        // The expiration of a token has no fraction of a second.
        closedAt.Should().BeOnOrAfter(expires.AddSeconds(-1));
        lasting.Connection.State.Should().Be(Microsoft.AspNetCore.SignalR.Client.HubConnectionState.Connected);
    }

    private static async Task<HttpStatusCode> ConnectAsync(HttpClient client, string path)
    {
        using var socket = new ClientWebSocket();
        socket.Options.CollectHttpResponseDetails = true;
        try
        {
            await socket.ConnectAsync(
                new UriBuilder(new Uri(client.BaseAddress!, path)) { Scheme = "ws" }.Uri, Cancellation);
        }
        catch (WebSocketException)
        {
            // The status tells why.
        }

        return socket.HttpStatusCode;
    }

    private static ApiFactory CreateApi()
    {
        var api = new ApiFactory(postgresPort: 1, rabbitMqPort: 1);
        // The server of the tests has no real sockets.
        api.UseKestrel(port: 0);

        return api;
    }
}
