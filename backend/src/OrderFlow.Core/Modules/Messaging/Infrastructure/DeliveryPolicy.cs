namespace OrderFlow.Core.Modules.Messaging.Infrastructure;

/// <summary>
/// The times and limits of publication and retry. They are not settings: some are part of the queues,
/// which cannot be changed after they are created. Only the tests replace them.
/// </summary>
public sealed record DeliveryPolicy
{
    /// <summary>How long a message waits before each new attempt to process it.</summary>
    public IReadOnlyList<TimeSpan> RetryDelays { get; init; } =
    [
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(10),
    ];

    /// <summary>The first attempt and one for each delay.</summary>
    public int MaxAttempts => RetryDelays.Count + 1;

    /// <summary>How long to wait before returning a message that could not be moved to another queue.</summary>
    public TimeSpan TransferFailurePause { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>The limit for the broker to confirm a publication, or a whole batch of the relay.</summary>
    public TimeSpan PublishTimeout { get; init; } = TimeSpan.FromSeconds(10);

    public int OutboxBatchSize { get; init; } = 50;

    /// <summary>Must be well above <see cref="PublishTimeout"/>, or other instances would publish the same batch.</summary>
    public TimeSpan OutboxLease { get; init; } = TimeSpan.FromSeconds(60);

    public TimeSpan OutboxPollInterval { get; init; } = TimeSpan.FromSeconds(1);

    public TimeSpan FirstPublishPause { get; init; } = TimeSpan.FromSeconds(5);

    public TimeSpan LongestPublishPause { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>The pause after a failed publication: it doubles with each attempt, up to a limit.</summary>
    /// <param name="attempts">How many times the message was claimed, including this one.</param>
    public TimeSpan GetPublishPause(int attempts)
    {
        // Attempts have no limit, but the power must not overflow.
        var pause = FirstPublishPause * Math.Pow(2, Math.Clamp(attempts - 1, 0, 30));

        return pause < LongestPublishPause ? pause : LongestPublishPause;
    }
}
