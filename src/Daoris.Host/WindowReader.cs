using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Views;

namespace Daoris.Host;

static class WindowReader
{
    // Recovery may itself need a live answer. Only the watch waits for it.
    public static Task RunAsync(this WindowAsks asks, Action<WindowAsk> offer,
        RecordWatch? watch = null, Task? watchAfter = null)
    {
        if (watch is null) return asks.TakeCardsAsync(offer);
        return asks.TakeCardsAsync(offer, follow: FollowAsync);

        async Task FollowAsync(Handle window, Task taking)
        {
            if (watchAfter is not null)
            {
                // A failed open detaches the handle without starting history.
                if (await Task.WhenAny(taking, watchAfter).ConfigureAwait(false) == taking) return;
                await watchAfter.ConfigureAwait(false);
            }
            // Unlike a live read, a replay read throws on detach. Interrupted history never reaches CaughtUp.
            var kinds = watch.Kinds.Distinct().Order(StringComparer.Ordinal).ToArray();
            var group = "window.watch/" + Hashes.Over(kinds);
            long through;
            try { through = await window.DeclareAndJoinAsync(group, kinds, fromStart: true).ConfigureAwait(false); }
            catch (ObjectDisposedException) when (asks.Closing) { return; }
            for (;;)
            {
                Read? next;
                try { next = await window.ReadThroughAsync(group, through).ConfigureAwait(false); }
                catch (ObjectDisposedException) when (asks.Closing) { return; }
                if (next is null) break;
                watch.Row(next);
            }
            watch.CaughtUp(through);
            while (await window.ReadAsync(group: group).ConfigureAwait(false) is { } row) watch.Row(row);
        }
    }
}
