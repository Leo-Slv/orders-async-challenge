using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrderFlow.IntegrationTests.Orders;
using OrderFlow.IntegrationTests.Realtime;
using OrderFlow.IntegrationTests.Tracing;

namespace OrderFlow.IntegrationTests.Auth;

/// <summary>Where the passwords and the tokens must not be. Runs alone, because the spans are global.</summary>
[Collection(nameof(TracingTests))]
public sealed class SecrecyTests(PostgresServer postgres)
{
    [Fact]
    public async Task Whole_flow_leaves_no_secret_in_the_database_the_logs_or_the_traces()
    {
        var recorder = new SpanRecorder();
        using var log = new CompleteLog();
        await using var api = await AuthApi.StartAsync(
            postgres,
            services =>
            {
                recorder.AddTo(services);
                services.AddSingleton<ILoggerProvider>(log);
            },
            ("OTEL_EXPORTER_OTLP_ENDPOINT", "http://127.0.0.1:1"));
        const string email = "marked-email@example.com";

        var registered = await api.RegisterAsync(email);
        await api.RegisterAsync(email);
        await api.LoginAsync(email, "marked-wrong-password");
        var loggedIn = await api.LoginAsync(email);
        var renewed = await api.RefreshAsync(registered.RefreshToken);
        await api.RefreshAsync(registered.RefreshToken);
        await using (await HubClient.ConnectAsync(api.Client, token: renewed.AccessToken))
        {
            (await api.GetOrdersAsync(renewed.AccessToken)).Should().Be(HttpStatusCode.OK);
        }

        // Refused for being expired, which the framework also logs.
        api.Clock.Now += TimeSpan.FromMinutes(20);
        (await api.GetOrdersAsync(renewed.AccessToken)).Should().Be(HttpStatusCode.Unauthorized);
        var connecting = () => HubClient.ConnectAsync(api.Client, token: renewed.AccessToken);
        await connecting.Should().ThrowAsync<Exception>();
        await api.LogoutAsync(loggedIn.RefreshToken);

        string[] secrets =
        [
            AuthApi.Password,
            "marked-wrong-password",
            .. new[] { registered, loggedIn, renewed }.SelectMany(session =>
                new[] { session.AccessToken, session.RefreshToken }),
        ];
        var rows = await api.QueryAsync(
            """
            SELECT row_to_json(u)::text FROM auth.users u
            UNION ALL SELECT row_to_json(s)::text FROM auth.sessions s
            UNION ALL SELECT row_to_json(t)::text FROM auth.refresh_tokens t
            """);
        rows.Should().HaveCount(1 + 2 + 3).And.AllSatisfy(row => row.Should().NotContainAny(secrets));

        await Eventually.TrueAsync(
            () => Task.FromResult(recorder.Spans.Count(span => span.Kind == ActivityKind.Server) >= 9),
            "the requests must be traced");
        log.Messages.Should().NotBeEmpty();
        recorder.Spans
            .SelectMany(span => span.TagObjects
                .Concat(span.Events.SelectMany(item => item.Tags))
                .Select(tag => $"{tag.Key}={tag.Value}")
                .Append(span.DisplayName)
                .Append(span.StatusDescription ?? ""))
            .Concat(log.Messages)
            .Should().AllSatisfy(text => text.Should().NotContainAny([.. secrets, "marked-email"]));
    }

    /// <summary>Keeps what the API logs with its real levels, including the scopes and the exceptions.</summary>
    private sealed class CompleteLog : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            Messages.Enqueue($"{state}");
            return null;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Messages.Enqueue($"{formatter(state, exception)} {exception}");

        public void Dispose()
        {
        }
    }
}
