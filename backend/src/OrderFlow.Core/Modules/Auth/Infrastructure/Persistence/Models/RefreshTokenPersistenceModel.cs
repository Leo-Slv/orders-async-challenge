namespace OrderFlow.Core.Modules.Auth.Infrastructure.Persistence.Models;

internal sealed class RefreshTokenPersistenceModel
{
    public required string TokenHash { get; init; }

    public required Guid SessionId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset? UsedAt { get; set; }
}
