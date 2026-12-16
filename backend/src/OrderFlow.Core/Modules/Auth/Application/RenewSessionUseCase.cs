using OrderFlow.Core.Modules.Auth.Application.Abstractions;
using OrderFlow.Core.Modules.Auth.Domain;

namespace OrderFlow.Core.Modules.Auth.Application;

/// <summary>Exchanges a refresh token for a new one.</summary>
public sealed class RenewSessionUseCase(
    ISessionRepository sessions,
    IUserRepository users,
    IAuthUnitOfWork unitOfWork,
    TimeProvider clock)
{
    /// <param name="refreshToken">Null when the browser has none.</param>
    /// <param name="cancellationToken">Cancels the reading and the saving.</param>
    public async Task<RenewSessionResult> ExecuteAsync(string? refreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(refreshToken))
        {
            return new RenewSessionResult.Ended();
        }

        var presented = RefreshTokenValue.Hash(refreshToken);
        while (true)
        {
            try
            {
                return await TryRenewAsync(presented, cancellationToken);
            }
            catch (SessionChangedException)
            {
                // Another request succeeded. Read again, this token is already used or the session revoked, so
                // it does not go on forever.
            }
        }
    }

    private async Task<RenewSessionResult> TryRenewAsync(string presented, CancellationToken cancellationToken)
    {
        var session = await sessions.FindByTokenAsync(presented, cancellationToken);
        if (session is null)
        {
            return new RenewSessionResult.Ended();
        }

        var next = RefreshTokenValue.Create();
        var renewal = session.Renew(presented, RefreshTokenValue.Hash(next), clock.GetUtcNow());
        if (renewal == SessionRenewal.JustUsed)
        {
            return new RenewSessionResult.Conflict();
        }

        if (renewal == SessionRenewal.Ended)
        {
            return new RenewSessionResult.Ended();
        }

        sessions.Update(session);
        if (renewal == SessionRenewal.Reused)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return new RenewSessionResult.Ended();
        }

        var user = await users.FindAsync(session.UserId, cancellationToken)
            ?? throw new InvalidOperationException("A session always has a user.");
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new RenewSessionResult.Renewed(new OpenedSession(user.Id, user.Name, next, session.ExpiresAt));
    }
}
