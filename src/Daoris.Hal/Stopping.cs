namespace Daoris.Hal;

/// <summary>The one way a tree is stopped within a grace, every implementation's, as systemd, Kubernetes and Orca stage a
/// stop: the input ends first, since the programs Daoris runs most end cleanly there and a signal arriving with it would
/// cut that short; a quarter of the grace later, at most a second, the polite signal if the tree still runs; at the
/// grace, the kill. Each wait ends when the tree does, on the clock the implementation is given.</summary>
public static class Stopping
{
    /// <summary>How long after the input's end the signal waits: a quarter of the grace, at most a second.</summary>
    public static TimeSpan SignalAfter(TimeSpan grace) => TimeSpan.FromTicks(Math.Min(grace.Ticks / 4, TimeSpan.TicksPerSecond));

    public static async Task<Exit> Within(ITree tree, TimeSpan grace, TimeProvider time)
    {
        if (tree.Exited.IsCompleted) return await tree.Exited;
        if (grace <= TimeSpan.Zero)
        {
            tree.Kill();
            return await tree.Exited;
        }
        var asked = time.GetTimestamp();
        tree.RequestStop();   // the input ends
        if (!await Ends(tree, SignalAfter(grace), time))
        {
            tree.RequestStop();   // the polite signal
            if (!await Ends(tree, grace - time.GetElapsedTime(asked), time)) tree.Kill();
        }
        return await tree.Exited;
    }

    static async Task<bool> Ends(ITree tree, TimeSpan within, TimeProvider time)
    {
        if (within <= TimeSpan.Zero) return tree.Exited.IsCompleted;
        try
        {
            await tree.Exited.WaitAsync(within, time);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }
}
