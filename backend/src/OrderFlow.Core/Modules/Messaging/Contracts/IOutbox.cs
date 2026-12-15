namespace OrderFlow.Core.Modules.Messaging.Contracts;

/// <summary>
/// Registers events to be published later. The module that owns the business data implements it
/// over its own DbContext, so that both are saved in the same transaction.
/// </summary>
public interface IOutbox
{
    /// <summary>Registers the event without saving it: the caller's unit of work does that.</summary>
    void Enqueue(IntegrationEvent integrationEvent);
}
