namespace OrderFlow.Core.Modules.Auth.Application.Abstractions;

/// <summary>A slow hash, with its own salt for each password.</summary>
public interface IPasswordHasher
{
    string Hash(string password);

    /// <param name="hash">
    /// Null when there is no such user: it fails after the same work, so that the time does not tell them apart.
    /// </param>
    /// <param name="password">As typed by the user.</param>
    PasswordCheck Check(string? hash, string password);
}

public enum PasswordCheck
{
    Wrong,
    Right,

    /// <summary>Right, but its hash has a lower cost than the current one.</summary>
    RightWithOldHash,
}
