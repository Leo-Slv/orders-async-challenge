using OrderFlow.Core.Modules.Messaging.Contracts;
using OrderFlow.Core.Modules.Orders.Application.Abstractions;
using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.Core.Modules.Orders.Application;

/// <summary>Starts the processing of an order, or resumes one that was interrupted.</summary>
public sealed class StartOrderProcessingUseCase(
    IOrderRepository orders,
    IInbox inbox,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <exception cref="ConcurrencyConflictException">Another delivery changed the order first.</exception>
    public async Task<StartOrderProcessingResult> ExecuteAsync(
        Guid messageId,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        if (await inbox.IsCompletedAsync(OrderProcessing.ConsumerName, messageId, cancellationToken))
        {
            return new StartOrderProcessingResult.AlreadyHandled();
        }

        var order = await orders.FindAsync(orderId, cancellationToken);
        if (order is null)
        {
            return new StartOrderProcessingResult.OrderNotFound();
        }

        if (order.Status == OrderStatus.Pending)
        {
            order.StartProcessing(clock.GetUtcNow());
            orders.Update(order);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return new StartOrderProcessingResult.InProgress(order.GetRemainingProcessingTime(clock.GetUtcNow()));
    }
}
