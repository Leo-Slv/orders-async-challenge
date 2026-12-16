using Microsoft.EntityFrameworkCore;
using OrderFlow.Core.Modules.Auth.Application.Abstractions;
using OrderFlow.Core.Modules.Auth.Domain;

namespace OrderFlow.Core.Modules.Auth.Infrastructure.Persistence;

internal sealed class SessionRepository(AuthDbContext context) : ISessionRepository
{
    public void Add(Session session) => context.Sessions.Add(SessionMapper.ToModel(session));

    public async Task<Session?> FindByTokenAsync(string tokenHash, CancellationToken cancellationToken)
    {
        var model = await context.Sessions
            .Include(session => session.Tokens.Where(token => token.TokenHash == tokenHash))
            .SingleOrDefaultAsync(
                session => session.Tokens.Any(token => token.TokenHash == tokenHash), cancellationToken);

        return model is null ? null : SessionMapper.ToDomain(model);
    }

    public void Update(Session session)
    {
        var tracked = context.Sessions.Local.FindEntry(session.Id)
            ?? throw new InvalidOperationException("The session was not loaded by this repository.");

        SessionMapper.ApplyChanges(session, tracked.Entity);
    }

    public Task RemoveExpiredAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        context.Sessions
            .Where(session => session.UserId == userId && session.ExpiresAt <= now)
            .ExecuteDeleteAsync(cancellationToken);
}
