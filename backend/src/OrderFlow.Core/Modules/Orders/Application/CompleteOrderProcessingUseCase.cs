using OrderFlow.Core.Modules.Messaging.Contracts;
using OrderFlow.Core.Modules.Orders.Application.Abstractions;
using OrderFlow.Core.Modules.Orders.Contracts.IntegrationEvents;
using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.Core.Modules.Orders.Application;

/// <summary>
/// Completes an order after its processing time. Run it in a different scope from the start, so that the
/// order is read again after the wait.
/// </summary>
public sealed class CompleteOrderProcessingUseCase(
    IOrderRepository orders,
    IInbox inbox,
    IOutbox outbox,
    IUnitOfWork unitOfWork,
    IIdGenerator ids,
    TimeProvider clock)
{
    /// <exception cref="ConcurrencyConflictException">Another delivery changed the order first.</exception>
    /// <exception cref="InvalidOrderTransitionException">The processing has not started.</exception>
    public async Task<CompleteOrderProcessingResult> ExecuteAsync(
        Guid messageId,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        if (await inbox.IsCompletedAsync(OrderProcessing.ConsumerName, messageId, cancellationToken))
        {
            return CompleteOrderProcessingResult.AlreadyHandled;
        }

        var order = await orders.FindAsync(orderId, cancellationToken);
        if (order is null)
        {
            return CompleteOrderProcessingResult.OrderNotFound;
        }

        var now = clock.GetUtcNow();
        // An order that is already completed only lacks the record in the inbox.
        if (order.Status != OrderStatus.Completed)
        {
            order.Complete(now);
            orders.Update(order);
            outbox.Enqueue(new OrderStatusChanged(
                ids.Create(now), order.Id, order.Status.ToString(), order.Version, order.History[^1].OccurredAt));
        }

        inbox.Complete(OrderProcessing.ConsumerName, messageId, now);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return CompleteOrderProcessingResult.Completed;
    }
}
