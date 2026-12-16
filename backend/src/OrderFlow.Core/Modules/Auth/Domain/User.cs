namespace OrderFlow.Core.Modules.Auth.Domain;

/// <summary>Who can enter the application. It has no relation to the customer of an order.</summary>
public sealed class User
{
    public const int MaxNameLength = 100;
    public const int MaxEmailLength = 254;

    private User(Guid id, string name, string email, string passwordHash, DateTimeOffset createdAt)
    {
        Id = id;
        Name = name;
        Email = email;
        PasswordHash = passwordHash;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public string Name { get; }

    /// <summary>As returned by <see cref="NormalizeEmail"/>, so that the same address is never two users.</summary>
    public string Email { get; }

    public string PasswordHash { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public static User Create(Guid id, string name, string email, string passwordHash, DateTimeOffset createdAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrEmpty(passwordHash);

        return new User(id, name.Trim(), NormalizeEmail(email), passwordHash, createdAt);
    }

    public static User Rehydrate(Guid id, string name, string email, string passwordHash, DateTimeOffset createdAt) =>
        new(id, name, email, passwordHash, createdAt);

    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    /// <summary>The same password, with a hash of a higher cost.</summary>
    public void UpgradePasswordHash(string passwordHash)
    {
        ArgumentException.ThrowIfNullOrEmpty(passwordHash);
        PasswordHash = passwordHash;
    }
}
