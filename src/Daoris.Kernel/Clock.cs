namespace Daoris.Kernel;

/// <summary>The units' one clock is the BCL's <see cref="TimeProvider"/>: the host wires <see cref="TimeProvider.System"/>, a test a clock it moves. A delay, a beat or
/// a deadline is made on it (<c>Task.Delay(span, clock)</c>, <c>new CancellationTokenSource(span, clock)</c>), so a test's clock fires it.</summary>
public static class Clocks
{
    /// <summary>Completes once the clock reads the time, or after a day, whichever is first: the caller reads the clock again.</summary>
    public static Task UntilAsync(this TimeProvider clock, DateTimeOffset at, CancellationToken ct)
    {
        var left = at - clock.GetUtcNow();
        return left <= TimeSpan.Zero ? Task.CompletedTask : Task.Delay(left < TimeSpan.FromDays(1) ? left : TimeSpan.FromDays(1), clock, ct);
    }
}
