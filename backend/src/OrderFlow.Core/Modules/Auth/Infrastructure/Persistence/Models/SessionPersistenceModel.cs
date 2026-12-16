namespace OrderFlow.Core.Modules.Auth.Infrastructure.Persistence.Models;

internal sealed class SessionPersistenceModel
{
    public required Guid Id { get; init; }

    public required Guid UserId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }

    public required DateTimeOffset? RevokedAt { get; set; }

    public required int Version { get; set; }

    public List<RefreshTokenPersistenceModel> Tokens { get; init; } = [];
}
