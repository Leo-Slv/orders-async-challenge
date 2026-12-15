namespace OrderFlow.Core.Modules.Orders.Application;

public enum CompleteOrderProcessingResult
{
    /// <summary>The order is completed and the message was registered in the inbox.</summary>
    Completed,

    /// <summary>Another delivery completed the message, so nothing changed.</summary>
    AlreadyHandled,

    OrderNotFound,
}
