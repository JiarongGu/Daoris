using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Views;

namespace Daoris.Host;

/// <summary>Serialises snapshots and status across replacements. A change belongs only to the stream that painted it.</summary>
public sealed class WindowFeed(Action<WindowStatus> publish, Action<WindowChange> send)
{
    readonly Lock gate = new();
    HostWindow? current;
    WindowStatus status = new(0, 0, false, [], null);
    public HostWindow? Current { get { lock (gate) return current; } }
    internal WindowStatus Status { get { lock (gate) return status; } }

    public Task<PressReply> PressAsync(PressRequest request, Func<Task<string?>> pick) =>
        Current?.PressAsync(request, pick) ?? Task.FromResult(PressReply.Denied("views.replaying", retryable: true));

    public Task<ContextReply> ContextAsync(ContextRequest request) =>
        Current?.ContextAsync(request) ?? Task.FromResult(new ContextReply([], [], 0, null, new(new("views.replaying"))));

    public OpenReply Open(OpenRequest request)
    {
        lock (gate)
        {
            if (current is null) return new(status, null, new(new("views.replaying")));
            var (snapshot, refusal) = current.Open(request, request.Held is { } held && held.Stream == status.Stream ? held.Seq : null);
            return new(status, snapshot, refusal);
        }
    }

    public async Task RunAsync(HostRuntime host, PressSeat seat, CancellationToken quit)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(quit);
        Task listener = Task.CompletedTask;

        // A replacement must not inherit a single buffered change, even if the
        // previous listener was in the middle of a paint during the drain.
        async Task Listen(HostWindow window, Task previous)
        {
            try
            {
                await previous.ConfigureAwait(false);
                await Follow(window).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (window.Closing.IsCancellationRequested) { }
            catch { stop.Cancel(); throw; }
        }

        var lifetime = host.RunAsync(seat, window => listener = Listen(window, listener), failure => Report(failure, quit), stop.Token);
        await DrainAsync(lifetime, () => listener).ConfigureAwait(false);
    }

    internal static async Task DrainAsync(Task host, Func<Task> lastListener)
    {
        // Only the host can install another listener. Join the final pair
        // together so a cancellation cannot outrank a fault on either side.
        await host.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await Task.WhenAll(host, lastListener()).ConfigureAwait(false);
    }

    void Publish(WindowStatus next)
    {
        status = next with { Revision = status.Revision + 1 };
        publish(status);
    }

    public static string Describe(RuntimeService.RestartRequired failure) =>
        failure.InnerException is { } cause ? $"{failure.Message} · {cause.Message}" : failure.Message;

    internal void Report(RuntimeService.RestartRequired failure, CancellationToken quit)
    {
        if (quit.IsCancellationRequested) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
        lock (gate)
        {
            // STATUS replaces the whole picture. Two losses can precede even
            // one page render. Keep the latest eight notices across streams.
            const int history = 7;
            RestartNotice[]? previous = status.Restart is { } prior
                ? [.. (prior.Previous ?? []).TakeLast(history - 1), prior with { Previous = null }]
                : null;
            Publish(status with { Restart = new(status.Revision + 1, Describe(failure), previous), Asks = [], Ready = false });
        }
    }

    Task Follow(HostWindow window)
    {
        long stream;
        lock (gate)
        {
            current = window;
            stream = status.Stream + 1;
            Publish(status with { Stream = stream, Ready = false, Asks = [] });
        }

        void Update(Permission[]? cards)
        {
            lock (gate)
                if (!window.Closing.IsCancellationRequested)
                    Publish(cards is null ? status with { Ready = true } : status with { Asks = cards });
        }

        return new Listener(window, Update, change => send(new(stream, change))).ListenAsync();
    }
}

/// <summary>One recovered host window. Cards can arrive while the record is
/// replaying, and can close while the transcript is waiting for its next paint.</summary>
sealed class Listener(HostWindow window, Action<Permission[]?> update, Action<ChangeMsg> send)
{
    public async Task ListenAsync()
    {
        using var end = CancellationTokenSource.CreateLinkedTokenSource(window.Closing);
        Task[] work = [CardsAsync(end.Token), PaintsAsync(end.Token), window.WatchLiveAsync(end.Token)];
        // A failed listener must wake its siblings even if the host has not yet
        // stopped. Join them all before the next stream can publish its status.
        await Task.WhenAny(work).ConfigureAwait(false);
        end.Cancel();
        try { await Task.WhenAll(work).ConfigureAwait(false); }
        catch (OperationCanceledException) when (window.Closing.IsCancellationRequested) { }
    }

    async Task CardsAsync(CancellationToken token)
    {
        var held = new List<WindowAsk>();
        var available = window.Asks.WaitToReadAsync(token).AsTask();
        while (!token.IsCancellationRequested)
        {
            var signal = await Task.WhenAny([available, .. held.Select(c => c.Closed)]).WaitAsync(token).ConfigureAwait(false);
            if (signal == available)
            {
                if (!await available.ConfigureAwait(false)) return;
                while (window.Asks.TryRead(out var card)) held.Add(card);
                available = window.Asks.WaitToReadAsync(token).AsTask();
            }
            held.RemoveAll(c => c.Closed.IsCompleted);
            if (!token.IsCancellationRequested) update([.. held.Select(Permission.Live).OrderBy(c => c.Deadline)]);
        }
    }

    internal static void Paint(CancellationToken token, CancellationToken closing, Func<ChangeMsg?> paint, Action<ChangeMsg> send)
    {
        if (token.IsCancellationRequested) return;
        // A newer callback can delay propagation to the listener's linked token.
        if (paint() is { } change && !token.IsCancellationRequested && !closing.IsCancellationRequested) send(change);
    }

    async Task PaintsAsync(CancellationToken token)
    {
        await window.Ready.WaitAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        update(null);
        var paint = window.Paint;
        while (!token.IsCancellationRequested)
        {
            await window.Changed.WaitAsync(token).ConfigureAwait(false);
            // The first fragment wakes the pump. Join the current text once
            // after a frame's worth of facts, with no timer while idle.
            await Task.Delay(TimeSpan.FromMilliseconds(16), token).ConfigureAwait(false);
            Paint(token, window.Closing, paint, send);
        }
    }
}
