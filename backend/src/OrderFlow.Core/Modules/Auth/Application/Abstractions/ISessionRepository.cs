using OrderFlow.Core.Modules.Auth.Domain;

namespace OrderFlow.Core.Modules.Auth.Application.Abstractions;

public interface ISessionRepository
{
    void Add(Session session);

    /// <summary>Finds the session of a refresh token, whether or not it can still be used.</summary>
    Task<Session?> FindByTokenAsync(string tokenHash, CancellationToken cancellationToken);

    /// <summary>Saves the changes of a session loaded by this repository.</summary>
    void Update(Session session);

    /// <summary>Takes effect at once, without waiting for the unit of work.</summary>
    Task RemoveExpiredAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);
}
