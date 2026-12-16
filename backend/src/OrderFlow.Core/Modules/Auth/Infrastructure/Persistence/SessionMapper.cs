using OrderFlow.Core.Modules.Auth.Domain;
using OrderFlow.Core.Modules.Auth.Infrastructure.Persistence.Models;

namespace OrderFlow.Core.Modules.Auth.Infrastructure.Persistence;

internal static class SessionMapper
{
    public static SessionPersistenceModel ToModel(Session session) => new()
    {
        Id = session.Id,
        UserId = session.UserId,
        CreatedAt = session.CreatedAt,
        ExpiresAt = session.ExpiresAt,
        RevokedAt = session.RevokedAt,
        Version = session.Version,
        Tokens = [.. session.Tokens.Select(token => ToModel(session.Id, token))],
    };

    /// <summary>The model must have been loaded with the presented token alone.</summary>
    public static Session ToDomain(SessionPersistenceModel model)
    {
        var presented = model.Tokens.Single();

        return Session.Rehydrate(
            model.Id,
            model.UserId,
            model.CreatedAt,
            model.ExpiresAt,
            model.RevokedAt,
            model.Version,
            new RefreshToken(presented.TokenHash, presented.CreatedAt, presented.UsedAt));
    }

    /// <summary>
    /// Copies what can change to the tracked model. EF Core keeps the version it loaded and only updates
    /// the row that still has it.
    /// </summary>
    public static void ApplyChanges(Session session, SessionPersistenceModel model)
    {
        model.RevokedAt = session.RevokedAt;
        model.Version = session.Version;
        foreach (var token in session.Tokens)
        {
            var stored = model.Tokens.Find(candidate => candidate.TokenHash == token.Hash);
            if (stored is null)
            {
                model.Tokens.Add(ToModel(session.Id, token));
            }
            else
            {
                stored.UsedAt = token.UsedAt;
            }
        }
    }

    private static RefreshTokenPersistenceModel ToModel(Guid sessionId, RefreshToken token) => new()
    {
        TokenHash = token.Hash,
        SessionId = sessionId,
        CreatedAt = token.CreatedAt,
        UsedAt = token.UsedAt,
    };
}
