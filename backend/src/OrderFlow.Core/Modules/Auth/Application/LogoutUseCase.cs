using OrderFlow.Core.Modules.Auth.Application.Abstractions;

namespace OrderFlow.Core.Modules.Auth.Application;

/// <summary>Ends the session of a refresh token. Without one, or if it has already ended, there is nothing to do.</summary>
public sealed class LogoutUseCase(ISessionRepository sessions, IAuthUnitOfWork unitOfWork, TimeProvider clock)
{
    public async Task ExecuteAsync(string? refreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(refreshToken))
        {
            return;
        }

        var presented = RefreshTokenValue.Hash(refreshToken);
        while (await sessions.FindByTokenAsync(presented, cancellationToken) is { } session
            && session.Revoke(clock.GetUtcNow()))
        {
            sessions.Update(session);
            try
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (SessionChangedException)
            {
                // It was renewed at the same time, and still has to be ended.
            }
        }
    }
}
