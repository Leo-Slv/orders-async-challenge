using System.Net;

namespace OrderFlow.IntegrationTests.Api;

/// <summary>
/// The check that protects the hub and the routes that act on the cookie of the session. It runs before
/// whatever answers in their addresses.
/// </summary>
public sealed class WebOriginCheckTests
{
    private const string WebOrigin = "http://localhost:3000";
    private const string Hub = "/hubs/orders";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("http://127.0.0.1:3000")]
    [InlineData("http://localhost:3001")]
    [InlineData("https://localhost:3000")]
    [InlineData("http://localhost:3000.example.com")]
    [InlineData("http://localhost:3000, http://localhost:3000")]
    [InlineData("null")]
    public async Task Other_origins_are_refused(string origin)
    {
        await using var api = CreateApi(WebOrigin);

        (await GetStatusAsync(api, Hub, origin)).Should().Be(HttpStatusCode.Forbidden);
        (await GetStatusAsync(api, "/auth/refresh", origin)).Should().Be(HttpStatusCode.Forbidden);
        (await GetStatusAsync(api, "/auth/logout", origin)).Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("/auth/refresh/")]
    [InlineData("/AUTH/Logout")]
    [InlineData("/hubs/orders/")]
    [InlineData("/HUBS/Orders")]
    [InlineData("/hubs/%6Frders")]
    [InlineData("/hubs/orders/negotiate")]
    [InlineData("/hubs/orders?id=1")]
    public async Task Other_forms_of_the_address_are_also_checked(string path)
    {
        await using var api = CreateApi(WebOrigin);

        (await GetStatusAsync(api, path, "http://localhost:3001")).Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(WebOrigin, WebOrigin)]
    [InlineData("HTTP://LocalHost:3000", WebOrigin)]
    [InlineData("https://Example.com:443", "https://example.com")]
    [InlineData(WebOrigin, null)]
    [InlineData("", null)]
    public async Task Web_origin_and_clients_without_origin_pass(string setting, string? origin)
    {
        await using var api = CreateApi(setting);

        (await GetStatusAsync(api, Hub, origin)).Should().NotBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(WebOrigin)]
    [InlineData("null")]
    public async Task Without_the_setting_every_origin_is_refused(string origin)
    {
        await using var api = CreateApi("");

        (await GetStatusAsync(api, Hub, origin)).Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Other_addresses_are_left_to_cors()
    {
        await using var api = CreateApi(WebOrigin);

        (await GetStatusAsync(api, "/health/live", "http://localhost:3001")).Should().Be(HttpStatusCode.OK);
        (await GetStatusAsync(api, "/hubs/orders-archive", "http://localhost:3001"))
            .Should().Be(HttpStatusCode.NotFound);
    }

    private static ApiFactory CreateApi(string setting) =>
        new(postgresPort: 1, rabbitMqPort: 1, ("Cors:WebOrigin", setting));

    private static async Task<HttpStatusCode> GetStatusAsync(ApiFactory api, string path, string? origin)
    {
        using var client = api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (origin is not null)
        {
            request.Headers.TryAddWithoutValidation("Origin", origin).Should().BeTrue();
        }

        using var response = await client.SendAsync(request, Cancellation);

        return response.StatusCode;
    }
}
