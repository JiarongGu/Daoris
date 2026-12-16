using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Views;

namespace Daoris.Host;

static class WindowReader
{
    const string Watch = "window.watch";

    // Recovery may itself need a live answer. Only the watch waits for it.
    public static Task RunAsync(this WindowAsks asks, Action<WindowAsk> offer, Action<Read> other,
        RecordWatch? watch = null, Task? watchAfter = null, Func<Read, Task>? beforeReplay = null)
    {
        if (watch is null) return asks.TakeCardsAsync(offer, other);
        return asks.TakeCardsAsync(offer, other, FollowAsync);

        async Task FollowAsync(Handle window, Task taking)
        {
            if (watchAfter is not null)
            {
                // A failed open detaches the handle without starting history.
                if (await Task.WhenAny(taking, watchAfter).ConfigureAwait(false) == taking) return;
                await watchAfter.ConfigureAwait(false);
            }
            var through = await window.DeclareAndJoinAsync(Watch, watch.Kinds, fromStart: true).ConfigureAwait(false);
            while (await window.ReadThroughAsync(Watch, through).ConfigureAwait(false) is { } row)
            {
                if (beforeReplay is not null) await beforeReplay(row).ConfigureAwait(false);
                watch.Row(row);
            }
            watch.CaughtUp(through);
            while (await window.ReadAsync(watches: true).ConfigureAwait(false) is { } row)
                (row.Group == Watch ? watch.Row : other)(row);
        }
    }
}
