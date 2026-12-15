using RabbitMQ.Client;

namespace OrderFlow.Core.Modules.Messaging.Infrastructure.RabbitMq;

/// <summary>
/// The connection shared by the whole process. It opens on first use, so the process starts without
/// the broker. Once open, the client recovers it after a failure; until then, each use retries.
/// </summary>
internal sealed class RabbitMqConnection(RabbitMqOptions options) : IAsyncDisposable
{
    // Shorter than the client's default (30 seconds), so an unanswered attempt soon gives way to another.
    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(10);

    private readonly ConnectionFactory _factory = new()
    {
        HostName = options.Host,
        Port = options.Port,
        UserName = options.Username,
        Password = options.Password,
        RequestedConnectionTimeout = AttemptTimeout,
        HandshakeContinuationTimeout = AttemptTimeout,
    };

    private readonly CancellationTokenSource _disposing = new();
    private readonly Lock _lock = new();
    private Task<IConnection>? _opening;

    /// <summary>
    /// Returns the shared connection, which may be closed while the client recovers it. The token
    /// cancels only the wait: the attempt is shared with other callers and goes on without this one.
    /// </summary>
    public Task<IConnection> GetAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (_opening is null or { IsFaulted: true } or { IsCanceled: true })
            {
                _opening = _factory.CreateConnectionAsync(_disposing.Token);
            }

            return _opening.WaitAsync(cancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        Task<IConnection>? opening;
        lock (_lock)
        {
            // From here on, a new attempt is born canceled.
            _disposing.Cancel();
            opening = _opening;
        }

        if (opening is null)
        {
            return;
        }

        await ((Task)opening).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (opening.IsCompletedSuccessfully)
        {
            await opening.Result.DisposeAsync();
        }
    }
}
