namespace OrderFlow.Core.Modules.Auth.Domain;

/// <param name="Hash">The token itself is known only by the browser.</param>
/// <param name="UsedAt">When it was exchanged for the next one. Null while it can still be used.</param>
public sealed record RefreshToken(string Hash, DateTimeOffset CreatedAt, DateTimeOffset? UsedAt = null);
