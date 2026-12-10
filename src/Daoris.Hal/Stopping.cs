namespace Daoris.Hal;

/// <summary>The one way a tree is stopped within a grace, every implementation's, as systemd, Kubernetes and Orca stage a
/// stop: the input ends first, since the programs Daoris runs most end cleanly there and a signal arriving with it would
/// cut that short; a quarter of the grace later, at most a second, the polite signal if the tree still runs; at the
/// grace, the kill. Each wait ends when the tree does, on the clock the implementation is given.</summary>
public static class Stopping
{
    /// <summary>The longest grace a stop takes: a stop is a matter of seconds, and a clock's wait has its own bound.</summary>
    public static readonly TimeSpan LongestGrace = TimeSpan.FromDays(1);

    /// <summary>One tree's stop as its implementation takes it: its end, the end of its input, the polite signal, the kill.
    /// Each step is taken at most once however often it is called, and changes nothing after the end.</summary>
    public sealed record Steps(Task<Exit> Exited, Action EndInput, Action Signal, Action Kill);

    /// <summary>How long after the input's end the signal waits: a quarter of the grace, at most a second.</summary>
    public static TimeSpan SignalAfter(TimeSpan grace) => TimeSpan.FromTicks(Math.Min(grace.Ticks / 4, TimeSpan.TicksPerSecond));

    /// <summary>Stops the tree within the grace; no grace kills at once. A grace out of bounds is refused before any step.</summary>
    public static Task<Exit> Within(Steps tree, TimeSpan grace, TimeProvider time) => Ladder(tree, Checked(grace), time);

    /// <summary>The grace, refused below zero or beyond <see cref="LongestGrace"/>: a stop of one tree or of many.</summary>
    public static TimeSpan Checked(TimeSpan grace)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(grace, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(grace, LongestGrace);
        return grace;
    }

    static async Task<Exit> Ladder(Steps tree, TimeSpan grace, TimeProvider time)
    {
        if (tree.Exited.IsCompleted) return await tree.Exited;
        if (grace == TimeSpan.Zero)
        {
            tree.Kill();
            return await tree.Exited;
        }
        var asked = time.GetTimestamp();
        tree.EndInput();
        if (!await Ends(tree.Exited, SignalAfter(grace), time))
        {
            tree.Signal();
            if (!await Ends(tree.Exited, grace - time.GetElapsedTime(asked), time)) tree.Kill();
        }
        return await tree.Exited;
    }

    static async Task<bool> Ends(Task<Exit> exited, TimeSpan within, TimeProvider time)
    {
        if (within <= TimeSpan.Zero) return exited.IsCompleted;
        try
        {
            await exited.WaitAsync(within, time);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }
}
