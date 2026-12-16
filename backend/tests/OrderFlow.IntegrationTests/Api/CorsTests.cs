using System.Net;
using System.Text;
using OrderFlow.IntegrationTests.Orders;

namespace OrderFlow.IntegrationTests.Api;

public sealed class CorsTests(PostgresServer postgres)
{
    private const string Setting = "Cors:WebOrigin";
    private const string WebOrigin = "http://localhost:3000";
    private const string ValidOrder = """{"customer":"Maria Silva","product":"Teclado","amount":199.90}""";
    private const string UnknownOrder = "/orders/0193c8f2-7a1e-7c3b-9d54-2f6a8e1b0c47";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Preflight_allows_creating_an_order_from_the_web_origin()
    {
        await using var api = CreateApi(WebOrigin);

        using var response = await PreflightAsync(api, WebOrigin, "POST", "authorization,content-type");

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        AllowedOrigin(response).Should().Be(WebOrigin);
        Header(response, "Access-Control-Allow-Methods").Should().Be("GET,POST");
        Header(response, "Access-Control-Allow-Headers").Should().Be("Content-Type,Authorization");
        Header(response, "Access-Control-Allow-Credentials").Should().Be("true");
        Header(response, "Access-Control-Max-Age").Should().Be("3600");
    }

    [Fact]
    public async Task Preflight_does_not_list_other_methods_or_headers()
    {
        await using var api = CreateApi(WebOrigin);

        using var response = await PreflightAsync(api, WebOrigin, "DELETE", "x-other");

        Header(response, "Access-Control-Allow-Methods").Should().Be("GET,POST");
        Header(response, "Access-Control-Allow-Headers").Should().Be("Content-Type,Authorization");
    }

    [Theory]
    [InlineData("http://127.0.0.1:3000")]
    [InlineData("http://localhost:3001")]
    [InlineData("https://localhost:3000")]
    [InlineData("http://localhost:3000.example.com")]
    [InlineData("null")]
    public async Task Other_origins_are_refused(string origin)
    {
        await using var api = CreateApi(WebOrigin);

        using var preflight = await PreflightAsync(api, origin, "POST", "content-type");
        using var response = await SendAsync(api, origin, HttpMethod.Get, "/health/live");

        AssertNoCorsHeaders(preflight);
        AssertNoCorsHeaders(response);
    }

    [Theory]
    [InlineData("POST", "/orders", ValidOrder, 201)]
    [InlineData("GET", "/orders", null, 200)]
    [InlineData("POST", "/orders", "{}", 400)]
    [InlineData("GET", "/orders/abc", null, 400)]
    [InlineData("GET", UnknownOrder, null, 404)]
    [InlineData("GET", "/unknown", null, 404)]
    public async Task Responses_are_readable_by_the_web_origin(string method, string path, string? body, int status)
    {
        var database = await postgres.CreateMigratedDatabaseAsync();
        await using var api = CreateApi(WebOrigin, ("ConnectionStrings:OrderFlow", database));

        using var response = await SendAsync(api, WebOrigin, new HttpMethod(method), path, body);

        ((int)response.StatusCode).Should().Be(status);
        AllowedOrigin(response).Should().Be(WebOrigin);
        Header(response, "Access-Control-Allow-Credentials").Should().Be("true");
    }

    /// <summary>Without it, the page could not tell that it has to renew the session from a lost network.</summary>
    [Fact]
    public async Task Refusal_for_lack_of_a_token_is_readable_by_the_web_origin()
    {
        await using var api = CreateApi(WebOrigin);
        using var client = api.CreateAnonymousClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/orders");
        request.Headers.Add("Origin", WebOrigin);

        using var response = await client.SendAsync(request, Cancellation);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        AllowedOrigin(response).Should().Be(WebOrigin);
    }

    [Fact]
    public async Task Unexpected_errors_are_readable_by_the_web_origin()
    {
        // The database is out of reach.
        await using var api = CreateApi(WebOrigin);

        using var response = await SendAsync(api, WebOrigin, HttpMethod.Get, "/orders");

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        AllowedOrigin(response).Should().Be(WebOrigin);
        (await response.Content.ReadAsStringAsync(Cancellation)).Should().Be(ErrorResponseTests.InternalError);
    }

    [Theory]
    [InlineData("HTTP://LocalHost:3000", "http://localhost:3000")]
    [InlineData("http://localhost:80", "http://localhost")]
    [InlineData("https://Example.com:443", "https://example.com")]
    [InlineData("https://example.com:80", "https://example.com:80")]
    [InlineData("http://127.0.0.1:3000", "http://127.0.0.1:3000")]
    [InlineData("http://[::1]:3000", "http://[::1]:3000")]
    [InlineData("https://pedidos-são.example", "https://xn--pedidos-so-n5a.example")]
    public async Task Setting_is_compared_in_the_format_sent_by_the_browser(string setting, string origin)
    {
        await using var api = CreateApi(setting);

        using var response = await SendAsync(api, origin, HttpMethod.Get, "/health/live");

        AllowedOrigin(response).Should().Be(origin);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Without_the_setting_the_api_starts_and_allows_no_origin(string? setting)
    {
        await using var api = setting is null ? new ApiFactory(postgresPort: 1, rabbitMqPort: 1) : CreateApi(setting);

        using var preflight = await PreflightAsync(api, WebOrigin, "POST", "content-type");
        using var response = await SendAsync(api, WebOrigin, HttpMethod.Get, "/health/live");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        AssertNoCorsHeaders(preflight);
        AssertNoCorsHeaders(response);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("null")]
    [InlineData("secret-part")]
    [InlineData("secret-part:3000")]
    [InlineData("//secret-part:3000")]
    [InlineData("http://")]
    [InlineData("http://*")]
    [InlineData("http://*.secret-part.com")]
    [InlineData("http://secret-part:port")]
    [InlineData("http://secret-part:70000")]
    [InlineData("http://secret-part:3000/")]
    [InlineData("http://secret-part:3000/orders")]
    [InlineData(@"http://secret-part:3000\orders")]
    [InlineData("http://secret-part:3000?a=b")]
    [InlineData("http://secret-part:3000#a")]
    [InlineData("http://user:secret-part@localhost:3000")]
    [InlineData("http://@secret-part:3000")]
    [InlineData(" http://secret-part:3000")]
    [InlineData("http://secret-part:3000,http://localhost:3001")]
    [InlineData("http://secret-part:3000;http://localhost:3001")]
    [InlineData("http://secret-part:3000 http://localhost:3001")]
    [InlineData("ftp://secret-part:3000")]
    [InlineData("ws://secret-part:3000")]
    [InlineData("file:///secret-part")]
    public async Task Startup_fails_with_an_invalid_setting_without_revealing_it(string setting)
    {
        await using var api = CreateApi(setting);

        var start = () => api.CreateClient();

        var exception = start.Should().Throw<InvalidOperationException>().Which;
        exception.Message.Should().Be(
            "Cors:WebOrigin must be a single http or https origin with only scheme, host and port, "
            + "such as http://localhost:3000. Set the Cors__WebOrigin environment variable.");
        exception.ToString().Should().NotContain("secret-part");
    }

    private static ApiFactory CreateApi(string origin, params (string Name, string Value)[] overrides) =>
        new(postgresPort: 1, rabbitMqPort: 1, [(Setting, origin), .. overrides]);

    private static async Task<HttpResponseMessage> PreflightAsync(
        ApiFactory api, string origin, string method, string headers)
    {
        using var client = api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/orders");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", method);
        request.Headers.Add("Access-Control-Request-Headers", headers);

        return await client.SendAsync(request, Cancellation);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        ApiFactory api, string origin, HttpMethod method, string path, string? body = null)
    {
        using var client = api.CreateClient();
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add("Origin", origin);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        return await client.SendAsync(request, Cancellation);
    }

    private static string? AllowedOrigin(HttpResponseMessage response) =>
        Header(response, "Access-Control-Allow-Origin");

    private static string? Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? string.Join(',', values) : null;

    private static void AssertNoCorsHeaders(HttpResponseMessage response) =>
        response.Headers.Should().NotContain(header =>
            header.Key.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase));
}
