namespace Daoris.Testing;

/// <summary>A clock the test moves: time stands until <see cref="Advance"/>. It keeps timestamps and no timers.</summary>
public sealed class ManualClock : TimeProvider
{
    long now;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => Interlocked.Read(ref now);

    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch + TimeSpan.FromTicks(GetTimestamp());

    public void Advance(TimeSpan by) => Interlocked.Add(ref now, by.Ticks);
}
