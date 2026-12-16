namespace OrderFlow.Core.Modules.Auth.Application;

public abstract record RegisterUserResult
{
    private RegisterUserResult()
    {
    }

    public sealed record Registered(OpenedSession Session) : RegisterUserResult;

    /// <param name="Errors">The messages of each invalid field, by its name in the HTTP contract.</param>
    public sealed record Invalid(IReadOnlyDictionary<string, string[]> Errors) : RegisterUserResult;

    public sealed record EmailTaken : RegisterUserResult;
}
