namespace OrderFlow.Core.Modules.Auth.Domain;

/// <summary>One login in one browser, kept by refresh tokens that work only once.</summary>
public sealed class Session
{
    /// <summary>Counted from the login. Renewing does not extend it.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    /// <summary>For how long a used token is taken for two tabs renewing together, and not for a stolen copy.</summary>
    public static readonly TimeSpan ReuseTolerance = TimeSpan.FromSeconds(10);

    private readonly List<RefreshToken> _tokens;

    private Session(
        Guid id,
        Guid userId,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt,
        DateTimeOffset? revokedAt,
        int version,
        IEnumerable<RefreshToken> tokens)
    {
        Id = id;
        UserId = userId;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
        RevokedAt = revokedAt;
        Version = version;
        _tokens = [.. tokens];
    }

    public Guid Id { get; }

    public Guid UserId { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset ExpiresAt { get; }

    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>Starts at 1 and grows with each change.</summary>
    public int Version { get; private set; }

    /// <summary>Only those loaded or created here: a stored session is read with the presented token alone.</summary>
    public IReadOnlyList<RefreshToken> Tokens => _tokens.AsReadOnly();

    public static Session Open(Guid id, Guid userId, string tokenHash, DateTimeOffset now) =>
        new(id, userId, now, now + Lifetime, revokedAt: null, version: 1, [new RefreshToken(tokenHash, now)]);

    public static Session Rehydrate(
        Guid id,
        Guid userId,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt,
        DateTimeOffset? revokedAt,
        int version,
        RefreshToken presented) =>
        new(id, userId, createdAt, expiresAt, revokedAt, version, [presented]);

    /// <summary>Exchanges a token for the next one. A token that was already used never gives another.</summary>
    public SessionRenewal Renew(string presentedHash, string nextHash, DateTimeOffset now)
    {
        var position = _tokens.FindIndex(token => token.Hash == presentedHash);
        if (position < 0)
        {
            throw new ArgumentException("The token does not belong to this session.", nameof(presentedHash));
        }

        if (RevokedAt is not null || now >= ExpiresAt)
        {
            return SessionRenewal.Ended;
        }

        if (_tokens[position].UsedAt is { } usedAt)
        {
            if (now - usedAt < ReuseTolerance)
            {
                return SessionRenewal.JustUsed;
            }

            Revoke(now);
            return SessionRenewal.Reused;
        }

        _tokens[position] = _tokens[position] with { UsedAt = now };
        _tokens.Add(new RefreshToken(nextHash, now));
        Version++;

        return SessionRenewal.Renewed;
    }

    /// <summary>Returns false if it was already revoked.</summary>
    public bool Revoke(DateTimeOffset now)
    {
        if (RevokedAt is not null)
        {
            return false;
        }

        RevokedAt = now;
        Version++;

        return true;
    }
}
