namespace OrderFlow.Core.Modules.Auth.Infrastructure.Persistence.Models;

internal sealed class UserPersistenceModel
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public required string Email { get; init; }

    public required string PasswordHash { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }
}
