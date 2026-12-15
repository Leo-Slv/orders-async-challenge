namespace OrderFlow.IntegrationTests.Worker;

/// <summary>Runs faster than the real clock, so that the 5 seconds of processing take half a second.</summary>
internal sealed class FastClock : TimeProvider
{
    private const int Speed = 10;

    private readonly DateTimeOffset _origin = System.GetUtcNow();
    private readonly long _start = System.GetTimestamp();

    public override DateTimeOffset GetUtcNow() => _origin + System.GetElapsedTime(_start) * Speed;

    public override long GetTimestamp() => _start + (System.GetTimestamp() - _start) * Speed;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        System.CreateTimer(
            callback, state, dueTime > TimeSpan.Zero ? dueTime / Speed : dueTime, period);
}
