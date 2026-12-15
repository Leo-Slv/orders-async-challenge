namespace OrderFlow.Core.Modules.Orders.Application;

public static class OrderProcessing
{
    /// <summary>
    /// Identifies the processing of orders in the inbox. Changing it would make the messages already
    /// completed look new.
    /// </summary>
    public const string ConsumerName = "order-processing";
}
