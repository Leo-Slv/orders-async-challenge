using OrderFlow.Core.Modules.Auth.Application.Abstractions;
using OrderFlow.Core.Modules.Auth.Domain;

namespace OrderFlow.UnitTests.Auth;

/// <summary>Everything that the use cases need, in memory. The tests of integration use the real ones.</summary>
internal sealed class FakeAuth
    : TimeProvider, IUserRepository, ISessionRepository, IAuthUnitOfWork, IPasswordHasher, ILoginLimit
{
    public DateTimeOffset Now { get; } = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    public List<User> Users { get; } = [];

    public List<Session> Sessions { get; } = [];

    public int Saves { get; private set; }

    /// <summary>The hash given to each check of a password.</summary>
    public List<string?> Checked { get; } = [];

    /// <summary>The e-mail of each attempt to log in.</summary>
    public List<string> Attempts { get; } = [];

    public bool LimitReached { get; set; }

    public bool HashesAreOld { get; set; }

    public override DateTimeOffset GetUtcNow() => Now;

    public void Add(User user) => Users.Add(user);

    public Task<User?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(Users.Find(user => user.Id == id));

    public Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
        Task.FromResult(Users.Find(user => user.Email == email));

    public void Update(User user) => Users.Should().Contain(user);

    public void Add(Session session) => Sessions.Add(session);

    public Task<Session?> FindByTokenAsync(string tokenHash, CancellationToken cancellationToken) =>
        Task.FromResult(Sessions.Find(session => session.Tokens.Any(token => token.Hash == tokenHash)));

    public void Update(Session session) => Sessions.Should().Contain(session);

    public Task RemoveExpiredAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        Saves++;
        return Task.CompletedTask;
    }

    public string Hash(string password) => HashesAreOld ? $"new hash of {password}" : $"hash of {password}";

    public PasswordCheck Check(string? hash, string password)
    {
        Checked.Add(hash);

        return hash != $"hash of {password}" ? PasswordCheck.Wrong
            : HashesAreOld ? PasswordCheck.RightWithOldHash
            : PasswordCheck.Right;
    }

    public bool TryEnter(string email)
    {
        Attempts.Add(email);

        return !LimitReached;
    }
}
