using System.Text.Json;
using OrderFlow.Core.Modules.Messaging.Contracts;
using OrderFlow.Core.Modules.Orders.Application;

namespace OrderFlow.Worker;

/// <summary>
/// Takes a new order through its processing. Each step runs in a scope of its own, so that nothing stays
/// open during the wait and the order is read again after it.
/// </summary>
internal sealed class OrderCreatedHandler(IServiceScopeFactory scopes, TimeProvider clock) : IMessageHandler
{
    private const int MaxTries = 3;

    public async Task HandleAsync(ReceivedMessage message, CancellationToken cancellationToken)
    {
        var orderId = ReadOrderId(message);

        var started = await ExecuteAsync<StartOrderProcessingUseCase, StartOrderProcessingResult>(
            useCase => useCase.ExecuteAsync(message.MessageId, orderId, cancellationToken));
        switch (started)
        {
            case StartOrderProcessingResult.AlreadyHandled:
                return;
            case StartOrderProcessingResult.OrderNotFound:
                throw OrderNotFound();
            case StartOrderProcessingResult.InProgress inProgress:
                await WaitAsync(inProgress.RemainingTime, cancellationToken);
                break;
        }

        var completed = await ExecuteAsync<CompleteOrderProcessingUseCase, CompleteOrderProcessingResult>(
            useCase => useCase.ExecuteAsync(message.MessageId, orderId, cancellationToken));
        if (completed == CompleteOrderProcessingResult.OrderNotFound)
        {
            throw OrderNotFound();
        }
    }

    private static Guid ReadOrderId(ReceivedMessage message)
    {
        if (message.Payload.ValueKind != JsonValueKind.Object
            || !message.Payload.TryGetProperty("orderId", out var property)
            || property.ValueKind != JsonValueKind.String
            || !property.TryGetGuid(out var orderId))
        {
            throw new PermanentMessageException("invalid_payload", "The payload has no valid orderId.");
        }

        return message.CorrelationId == orderId
            ? orderId
            : throw new PermanentMessageException(
                "correlation_mismatch", "The correlationId is not the id of the order.");
    }

    private static PermanentMessageException OrderNotFound() =>
        new("order_not_found", "The order of the message does not exist.");

    /// <summary>
    /// After a conflict, the use case reads the order again and decides from there. If conflicts persist,
    /// the exception leaves and the message is retried later.
    /// </summary>
    private async Task<TResult> ExecuteAsync<TUseCase, TResult>(Func<TUseCase, Task<TResult>> execute)
        where TUseCase : notnull
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                return await execute(scope.ServiceProvider.GetRequiredService<TUseCase>());
            }
            catch (ConcurrencyConflictException) when (attempt < MaxTries)
            {
            }
        }
    }

    // Timers ignore fractions of a millisecond and may fire slightly early, but the wait must not be shorter.
    private async Task WaitAsync(TimeSpan duration, CancellationToken cancellationToken)
    {
        var start = clock.GetTimestamp();
        while (duration - clock.GetElapsedTime(start) is var remaining && remaining > TimeSpan.Zero)
        {
            await Task.Delay(
                TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds)), clock, cancellationToken);
        }
    }
}
