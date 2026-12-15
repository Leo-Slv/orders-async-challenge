using RabbitMQ.Client;

namespace OrderFlow.Core.Modules.Messaging.Infrastructure.RabbitMq;

/// <summary>Prepares the properties of a message that goes to a retry queue or to the failed queue.</summary>
internal static class DeliveryCopy
{
    private const string AttemptHeader = "orderflow-attempt";
    private const string ReasonHeader = "orderflow-failure-reason";
    private const string FailedAtHeader = "orderflow-failed-at";
    private const string ExceptionHeader = "orderflow-exception-type";

    // Written by the broker or the client for one delivery. CC would also send the copy to other queues.
    private static readonly string[] DiscardedHeaders =
        ["x-death", "x-delivery-count", "x-acquired-count", Constants.PublishSequenceNumberHeader, "CC"];

    /// <summary>The attempt this delivery stands for, starting at 1.</summary>
    public static int GetAttempt(IReadOnlyBasicProperties properties) =>
        properties.Headers?.TryGetValue(AttemptHeader, out var value) == true && value is int and > 0
            ? (int)value
            : 1;

    public static BasicProperties ForRetry(IReadOnlyBasicProperties original, int nextAttempt)
    {
        var copy = Copy(original);
        copy.Headers![AttemptHeader] = nextAttempt;

        return copy;
    }

    /// <summary>The message of the exception stays in the log: it may reveal internal details.</summary>
    public static BasicProperties ForFailure(
        IReadOnlyBasicProperties original,
        int attempt,
        string reason,
        Exception exception,
        DateTimeOffset failedAt)
    {
        var copy = Copy(original);
        copy.Headers![AttemptHeader] = attempt;
        copy.Headers[ReasonHeader] = reason;
        copy.Headers[FailedAtHeader] = failedAt.UtcDateTime.ToString("O");
        copy.Headers[ExceptionHeader] = exception.GetType().FullName;

        return copy;
    }

    private static BasicProperties Copy(IReadOnlyBasicProperties original)
    {
        var copy = new BasicProperties(original)
        {
            Persistent = true,
            Headers = new Dictionary<string, object?>(original.Headers ?? new Dictionary<string, object?>()),
        };
        foreach (var header in DiscardedHeaders)
        {
            copy.Headers.Remove(header);
        }

        // An expiration would make the copy disappear, and the broker refuses the id of another user.
        copy.ClearExpiration();
        copy.ClearUserId();

        return copy;
    }
}
