using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace OrderFlow.Core.Modules.Messaging.Infrastructure.RabbitMq;

/// <summary>
/// A service that depends on the broker. Its work runs in sessions, each with its own channels: when one
/// ends, for any reason but the shutdown, another begins.
/// </summary>
internal abstract class BrokerService(ILogger logger) : BackgroundService
{
    private static readonly TimeSpan RestartDelay = TimeSpan.FromSeconds(1);

    private string? _lastProblem;

    /// <summary>Whether the service is really working now, and not just running.</summary>
    public abstract bool IsOperational { get; }

    protected abstract Task RunSessionAsync(CancellationToken stoppingToken);

    protected sealed override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunSessionAsync(stoppingToken);
            }
            catch (Exception) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                LogProblem(exception);
            }

            await Task.Delay(RestartDelay, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    protected void LogWorking()
    {
        _lastProblem = null;
        logger.LogInformation("{Service} is working.", GetType().Name);
    }

    // While the cause is the same, only the first failure is worth a warning.
    private void LogProblem(Exception exception)
    {
        var problem = $"{exception.GetType()}: {exception.Message}";
        var level = problem == _lastProblem ? LogLevel.Debug : LogLevel.Warning;
        _lastProblem = problem;
        logger.Log(level, exception, "{Service} was interrupted and will start again.", GetType().Name);
    }
}
