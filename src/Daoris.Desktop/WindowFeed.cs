using Daoris.Configuration;
using Daoris.Host;
using Daoris.Views;

namespace Daoris.Desktop;

/// <summary>One recovered host window. Cards can arrive while the record is
/// replaying, and can close while the transcript is waiting for its next paint.</summary>
sealed class WindowFeed(HostWindow window, Action ready, Action<Permission[], PermissionReceipt[]> replace, Action<ChangeMsg> send)
{
    public async Task ListenAsync()
    {
        using var end = CancellationTokenSource.CreateLinkedTokenSource(window.Closing);
        var cards = CardsAsync(end.Token);
        var paints = PaintsAsync(end.Token);
        // A failed listener must wake its sibling even if the host has not yet
        // stopped. Join both before the next stream can publish its status.
        await Task.WhenAny(cards, paints).ConfigureAwait(false);
        end.Cancel();
        try { await Task.WhenAll(cards, paints).ConfigureAwait(false); }
        catch (OperationCanceledException) when (window.Closing.IsCancellationRequested) { }
    }

    async Task CardsAsync(CancellationToken token)
    {
        var held = new List<WindowAsk>();
        var available = window.Asks.WaitToReadAsync(token).AsTask();
        var changes = window.Receipts.Changed;
        var receipts = window.Receipts.Read();
        if (receipts.Length > 0) replace([], receipts);
        while (!token.IsCancellationRequested)
        {
            var signal = await Task.WhenAny([available, changes, .. held.Select(c => c.Closed)]).WaitAsync(token).ConfigureAwait(false);
            if (signal == available)
            {
                if (!await available.ConfigureAwait(false)) return;
                while (window.Asks.TryRead(out var card)) held.Add(card);
                available = window.Asks.WaitToReadAsync(token).AsTask();
            }
            var removed = held.RemoveAll(c => c.Closed.IsCompleted);
            if (changes.IsCompleted || removed != 0)
            {
                var onlyEndings = signal == changes && removed == 0;
                changes = window.Receipts.Changed;
                var next = window.Receipts.Read();
                if (onlyEndings && receipts.SequenceEqual(next)) continue;
                receipts = next;
            }
            if (!token.IsCancellationRequested)
                replace([.. held.Select(window.Receipts.Live).OrderBy(c => c.Deadline)], receipts);
        }
    }

    async Task PaintsAsync(CancellationToken token)
    {
        await window.Initial.WaitAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        ready();
        while (!token.IsCancellationRequested)
        {
            await window.Changed.WaitAsync(token).ConfigureAwait(false);
            // The first fragment wakes the pump. Join the current text once
            // after a frame's worth of facts, with no timer while idle.
            await Task.Delay(TimeSpan.FromMilliseconds(16), token).ConfigureAwait(false);
            if (window.Paint() is { } change) send(change);
        }
    }
}
