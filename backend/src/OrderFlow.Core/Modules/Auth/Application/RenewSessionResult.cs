namespace OrderFlow.Core.Modules.Auth.Application;

public abstract record RenewSessionResult
{
    private RenewSessionResult()
    {
    }

    public sealed record Renewed(OpenedSession Session) : RenewSessionResult;

    /// <summary>Another request used the token a moment ago. The session goes on.</summary>
    public sealed record Conflict : RenewSessionResult;

    public sealed record Ended : RenewSessionResult;
}
