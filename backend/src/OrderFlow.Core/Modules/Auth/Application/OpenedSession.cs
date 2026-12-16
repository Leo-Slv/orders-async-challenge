namespace OrderFlow.Core.Modules.Auth.Application;

/// <param name="RefreshToken">Secret: only for the browser of the user, never for logs or storage.</param>
/// <param name="ExpiresAt">When the session ends, however many times it is renewed.</param>
public sealed record OpenedSession(Guid UserId, string UserName, string RefreshToken, DateTimeOffset ExpiresAt)
{
    // The generated one would show the token.
    public override string ToString() => $"{nameof(OpenedSession)} {{ UserId = {UserId} }}";
}
