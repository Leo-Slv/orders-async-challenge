using System.Diagnostics;

namespace OrderFlow.IntegrationTests;

/// <summary>Waits for a condition, never for a fixed time.</summary>
internal static class Eventually
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(50);

    public static async Task TrueAsync(Func<Task<bool>> condition, string because)
    {
        var waiting = Stopwatch.StartNew();
        while (!await condition())
        {
            waiting.Elapsed.Should().BeLessThan(Limit, because);
            await Task.Delay(Interval, TestContext.Current.CancellationToken);
        }
    }
}
