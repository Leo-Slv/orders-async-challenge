using OrderFlow.Core.Modules.Auth.Domain;

namespace OrderFlow.Core.Modules.Auth.Application.Abstractions;

public interface IUserRepository
{
    void Add(User user);

    Task<User?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <param name="email">Already normalized.</param>
    Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken);

    /// <summary>Saves the changes of a user loaded by this repository.</summary>
    void Update(User user);
}
