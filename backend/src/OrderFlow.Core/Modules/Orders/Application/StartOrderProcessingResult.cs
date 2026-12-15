namespace OrderFlow.Core.Modules.Orders.Application;

public abstract record StartOrderProcessingResult
{
    private StartOrderProcessingResult()
    {
    }

    /// <summary>The processing can be completed after the remaining time.</summary>
    /// <param name="RemainingTime">Zero when there is nothing left to wait for.</param>
    public sealed record InProgress(TimeSpan RemainingTime) : StartOrderProcessingResult;

    /// <summary>A previous delivery completed the message, so there is nothing left to do.</summary>
    public sealed record AlreadyHandled : StartOrderProcessingResult;

    public sealed record OrderNotFound : StartOrderProcessingResult;
}
