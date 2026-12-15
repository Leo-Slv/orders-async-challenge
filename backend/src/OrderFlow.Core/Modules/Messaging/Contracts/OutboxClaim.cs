namespace OrderFlow.Core.Modules.Messaging.Contracts;

/// <summary>A batch of messages that one relay instance may publish until the lease expires.</summary>
/// <param name="ClaimId">Proves ownership when marking or releasing the messages.</param>
/// <param name="Messages">The claimed messages, oldest first.</param>
public sealed record OutboxClaim(Guid ClaimId, IReadOnlyList<OutboxMessage> Messages);
