using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using Npgsql;
using OrderFlow.IntegrationTests.Api;
using OrderFlow.IntegrationTests.Orders;

namespace OrderFlow.IntegrationTests.Auth;

/// <summary>The real API over a database of its own, with a clock that the test moves. The broker is unreachable.</summary>
internal sealed class AuthApi : IAsyncDisposable
{
    public const string WebOrigin = "http://localhost:3000";
    public const string Email = "maria@example.com";

    /// <summary>Made up, and easy to look for in the database and in the logs.</summary>
    public const string Password = "marked-password";

    private readonly ApiFactory _factory;

    private AuthApi(
        string connectionString,
        Action<IServiceCollection>? replaceServices,
        (string Name, string Value)[] settings)
    {
        _factory = new ApiFactory(
            postgresPort: 1,
            rabbitMqPort: 1,
            [("ConnectionStrings:OrderFlow", connectionString), ("Cors:WebOrigin", WebOrigin), .. settings])
        {
            ReplaceServices = services =>
            {
                services.AddSingleton<TimeProvider>(Clock);
                replaceServices?.Invoke(services);
            },
        };
        _factory.UseKestrel(port: 0);
        // The client of the factory keeps the cookies of a real server, whatever its options say, and would send
        // the newest refresh token together with the one that the test chose.
        using var started = _factory.CreateAnonymousClient();
        Client = new HttpClient(new SocketsHttpHandler { UseCookies = false }) { BaseAddress = started.BaseAddress };
        Database = NpgsqlDataSource.Create(connectionString);
    }

    public FixedClock Clock { get; } = new(DateTimeOffset.UtcNow);

    /// <summary>On a real port. Sends neither a token nor a cookie by itself.</summary>
    public HttpClient Client { get; }

    public NpgsqlDataSource Database { get; }

    public IServiceProvider Services => _factory.Services;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public static async Task<AuthApi> StartAsync(
        PostgresServer postgres,
        Action<IServiceCollection>? replaceServices = null,
        params (string Name, string Value)[] settings) =>
        new(await postgres.CreateMigratedDatabaseAsync(), replaceServices, settings);

    public Task<AuthResponse> RegisterAsync(string email = Email, string password = Password, string name = "Maria Silva") =>
        PostAsync("/auth/register", JsonSerializer.Serialize(new { name, email, password }));

    public Task<AuthResponse> LoginAsync(string email = Email, string password = Password) =>
        PostAsync("/auth/login", JsonSerializer.Serialize(new { email, password }));

    public Task<AuthResponse> RefreshAsync(string? refreshToken) =>
        PostAsync("/auth/refresh", body: null, refreshToken);

    public Task<AuthResponse> LogoutAsync(string? refreshToken) =>
        PostAsync("/auth/logout", body: null, refreshToken);

    public async Task<AuthResponse> PostAsync(string path, string? body, string? refreshToken = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("Origin", WebOrigin);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        if (refreshToken is not null)
        {
            request.Headers.Add("Cookie", $"orderflow_refresh={refreshToken}");
        }

        using var response = await Client.SendAsync(request, Cancellation);

        return await AuthResponse.ReadAsync(response);
    }

    public async Task<HttpStatusCode> GetOrdersAsync(string? accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/orders");
        request.Headers.Authorization =
            accessToken is null ? null : new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await Client.SendAsync(request, Cancellation);

        return response.StatusCode;
    }

    public async Task<List<string>> QueryAsync(string sql)
    {
        await using var command = Database.CreateCommand(sql);
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        var rows = new List<string>();
        while (await reader.ReadAsync(Cancellation))
        {
            rows.Add(reader.GetValue(0).ToString()!);
        }

        return rows;
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Database.DisposeAsync();
        await _factory.DisposeAsync();
    }
}

/// <param name="Cookie">Null when the response does not change it.</param>
internal sealed record AuthResponse(HttpStatusCode Status, string Body, string? CacheControl, SetCookieHeaderValue? Cookie)
{
    public string AccessToken => Json.GetProperty("accessToken").GetString()!;

    public string Code => Json.GetProperty("code").GetString()!;

    /// <summary>The one to be presented next.</summary>
    public string RefreshToken => Cookie?.Value.Value ?? throw new InvalidOperationException("There is no cookie.");

    public bool DeletesCookie => Cookie is { Value.Length: 0 } && Cookie.Expires < DateTimeOffset.UtcNow.AddYears(-1);

    private JsonElement Json => JsonDocument.Parse(Body).RootElement;

    public static async Task<AuthResponse> ReadAsync(HttpResponseMessage response) => new(
        response.StatusCode,
        await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken),
        response.Headers.CacheControl?.ToString(),
        response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? SetCookieHeaderValue.Parse(cookies.Single())
            : null);
}
