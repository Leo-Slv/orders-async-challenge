namespace OrderFlow.Core.Modules.Messaging.Contracts;

/// <summary>The message can never be processed, so it goes to the failed queue without retries.</summary>
/// <param name="reason">A stable snake_case code, stored with the message in the failed queue.</param>
/// <param name="message">Details for the log only.</param>
/// <param name="innerException">The original failure, if any.</param>
public sealed class PermanentMessageException(string reason, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public string Reason { get; } = reason;
}
