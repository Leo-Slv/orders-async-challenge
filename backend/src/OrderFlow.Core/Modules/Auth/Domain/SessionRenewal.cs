namespace OrderFlow.Core.Modules.Auth.Domain;

public enum SessionRenewal
{
    /// <summary>The token was exchanged for the new one.</summary>
    Renewed,

    /// <summary>The token was exchanged a moment ago, probably by another tab. Nothing changed.</summary>
    JustUsed,

    /// <summary>The token had been exchanged before, so someone has a copy of it. The session was revoked.</summary>
    Reused,

    /// <summary>The session had already expired or been revoked. Nothing changed.</summary>
    Ended,
}
