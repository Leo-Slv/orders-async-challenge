using OrderFlow.Core.Modules.Messaging.Contracts;
using OrderFlow.Core.Modules.Orders.Application.Abstractions;
using OrderFlow.Core.Modules.Orders.Contracts.IntegrationEvents;
using OrderFlow.Core.Modules.Orders.Domain;

namespace OrderFlow.Core.Modules.Orders.Application;

/// <summary>Starts the processing of an order, or resumes one that was interrupted.</summary>
public sealed class StartOrderProcessingUseCase(
    IOrderRepository orders,
    IInbox inbox,
    IOutbox outbox,
    IUnitOfWork unitOfWork,
    IIdGenerator ids,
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
            var now = clock.GetUtcNow();
            order.StartProcessing(now);
            orders.Update(order);
            outbox.Enqueue(new OrderStatusChanged(
                ids.Create(now), order.Id, order.Status.ToString(), order.Version, order.History[^1].OccurredAt));
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return new StartOrderProcessingResult.InProgress(order.GetRemainingProcessingTime(clock.GetUtcNow()));
    }
}
