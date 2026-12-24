namespace Daoris.Hal;

/// <summary>How long a program is given to end by itself once it is to end, whoever ends it: after its input ended, for one
/// that finishes when nothing more can come, and then after the system's ask. Only its starter knows which of the two it
/// heeds, so both come with its start. The two are never sent together: a program that would have finished at its input's
/// end is cut short by an ask it takes no notice of. None is no time at all: the program is killed.</summary>
public readonly record struct Grace(TimeSpan AfterInput, TimeSpan AfterAsk)
{
    /// <summary>Gives a program its time, and returns once it has ended or nothing is left but to kill it.</summary>
    public async Task GiveAsync(ITree tree, TimeProvider clock)
    {
        await tree.Input.DisposeAsync().ConfigureAwait(false);
        if (await EndedAsync(tree, AfterInput, clock).ConfigureAwait(false)) return;
        if (AfterAsk > TimeSpan.Zero && tree.RequestStop()) await EndedAsync(tree, AfterAsk, clock).ConfigureAwait(false);
    }

    static async Task<bool> EndedAsync(ITree tree, TimeSpan within, TimeProvider clock)
    {
        if (within > TimeSpan.Zero)
            try { await tree.Exited.WaitAsync(within, clock).ConfigureAwait(false); }
            catch (TimeoutException) { }
        return tree.Exited.IsCompleted;
    }
}
