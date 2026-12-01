namespace Daoris.Kernel;

public interface IClock
{
    DateTimeOffset Now { get; }

    /// <summary>Completes once the clock reads the time, or after a day, whichever is first: the caller reads the clock again. A test's clock
    /// completes it when it is set past the time.</summary>
    Task UntilAsync(DateTimeOffset at, CancellationToken ct)
    {
        var left = at - Now;
        return left <= TimeSpan.Zero ? Task.CompletedTask : Task.Delay(left < TimeSpan.FromDays(1) ? left : TimeSpan.FromDays(1), ct);
    }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset Now => DateTimeOffset.UtcNow;
}
