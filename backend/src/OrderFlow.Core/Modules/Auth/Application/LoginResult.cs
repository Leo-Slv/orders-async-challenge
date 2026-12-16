namespace OrderFlow.Core.Modules.Auth.Application;

public abstract record LoginResult
{
    private LoginResult()
    {
    }

    public sealed record LoggedIn(OpenedSession Session) : LoginResult;

    /// <param name="Errors">The messages of each invalid field, by its name in the HTTP contract.</param>
    public sealed record Invalid(IReadOnlyDictionary<string, string[]> Errors) : LoginResult;

    /// <summary>Does not say which of the two was wrong.</summary>
    public sealed record WrongCredentials : LoginResult;

    public sealed record TooManyAttempts : LoginResult;
}
