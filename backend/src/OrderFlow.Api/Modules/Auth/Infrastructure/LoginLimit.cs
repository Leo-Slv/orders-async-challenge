using System.Threading.RateLimiting;
using OrderFlow.Core.Modules.Auth.Application.Abstractions;

namespace OrderFlow.Api.Modules.Auth.Infrastructure;

/// <summary>
/// Counts in memory, as there is a single instance of the API. The limit is not by address because, in Docker,
/// everyone arrives with the same one.
/// </summary>
internal sealed class LoginLimit : ILoginLimit, IDisposable
{
    public const int Attempts = 5;

    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    // Also forgets the e-mails that are no longer used.
    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(
        email => RateLimitPartition.GetFixedWindowLimiter(
            email, _ => new FixedWindowRateLimiterOptions { PermitLimit = Attempts, Window = Window }));

    public bool TryEnter(string email)
    {
        using var lease = _limiter.AttemptAcquire(email);

        return lease.IsAcquired;
    }

    public void Dispose() => _limiter.Dispose();
}
