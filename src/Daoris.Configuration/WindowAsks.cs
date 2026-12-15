using System.Collections.Concurrent;
using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>A live card (note 46). Its version is unique to this take. Remove it when Closed completes,
/// including on kernel shutdown. The kernel interrupts every held take at stop, so this signal
/// does not depend on another clock tick or lease renewal.</summary>
public sealed record WindowAsk(Stored Message, long Version, Task Closed);

/// <summary>What Views follows. Row receives the same watch in replay and live order. CaughtUp marks the last
/// position covered by replay, even when no row of these kinds was at that position.</summary>
public sealed record WindowWatch(IEnumerable<string> Kinds, Action<Read> Row, Action<long> CaughtUp);

/// <summary>The sole reader of the window handle. It follows the record and holds configuration's live asks.</summary>
public sealed class WindowAsks
{
    public const string Group = "window.asks";
    const string Watch = "window.watch";

    sealed record Pending(Read Take, TaskCompletionSource Done);
    readonly ConcurrentDictionary<(long Seq, long Version), Pending> live = new();
    readonly Handle window;
    readonly TimeProvider clock;
    readonly TimeSpan renewal;
    int started;
    volatile bool closing;

    WindowAsks(Handle window, TimeSpan lease, TimeProvider clock) =>
        (this.window, this.clock, renewal) = (window, clock, lease / 2);

    /// <summary>Join before opening the runtime. No person's wait holds up another take.</summary>
    public static async Task<WindowAsks> OpenAsync(Handle window, TimeSpan lease, TimeProvider clock)
    {
        await window.DeclareAndJoinAsync(Group, [ConfigurationService.Ask], int.MaxValue, lease).ConfigureAwait(false);
        return new(window, lease, clock);
    }

    /// <summary>Finish replay before the first ordinary read can advance its cursor. Only the taking group offers
    /// cards. Any other reading, such as a request about the window, goes to the caller.</summary>
    public async Task RunAsync(Action<WindowAsk> offer, Action<Read> other, WindowWatch? watch = null)
    {
        if (Interlocked.Exchange(ref started, 1) != 0) throw new InvalidOperationException("the window reader has already started");
        var holding = new List<Task>();
        try
        {
            if (watch is not null)
            {
                var through = await window.DeclareAndJoinAsync(Watch, watch.Kinds, fromStart: true).ConfigureAwait(false);
                while (await window.ReadThroughAsync(Watch, through).ConfigureAwait(false) is { } row) watch.Row(row);
                watch.CaughtUp(through);
            }
            while (await window.ReadAsync().ConfigureAwait(false) is { } read)
            {
                if (read is not { Group: Group, Request: true, Message.Message.Kind: ConfigurationService.Ask })
                {
                    if (read.Group == Watch && watch is not null) watch.Row(read);
                    else other(read);
                    continue;
                }

                var pending = new Pending(read, new(TaskCreationOptions.RunContinuationsAsynchronously));
                live[(read.Message.Seq, read.Receipt)] = pending;
                var closed = HoldAsync(pending);
                holding.RemoveAll(t => t.IsCompletedSuccessfully);
                holding.Add(closed);
                if (!closing && !read.Ended.IsCancellationRequested) offer(new(read.Message, read.Receipt, closed));
            }
        }
        finally
        {
            // Detach first so even a failing callback ends every outstanding take and wakes its renewal.
            await window.DisposeAsync().ConfigureAwait(false);
            await Task.WhenAll(holding).ConfigureAwait(false);
        }
    }

    async Task HoldAsync(Pending pending)
    {
        var (take, done) = pending;
        using var ended = take.Ended.Register(() => done.TrySetResult());
        try
        {
            while (!done.Task.IsCompleted)
            {
                try { await done.Task.WaitAsync(renewal, clock).ConfigureAwait(false); }
                catch (TimeoutException)
                {
                    if ((await window.Renew(take.Receipt).ConfigureAwait(false)).Verdict != Verdict.Admitted) break;
                }
            }
            // Withdrawal ends the request but its reader still holds the take.
            if (take.Ended.IsCancellationRequested) await window.Acknowledge(take.Receipt).ConfigureAwait(false);
        }
        catch (InvalidOperationException) { }   // detached handle or stopped kernel, both end the take
        finally { live.TryRemove((take.Message.Seq, take.Receipt), out _); }
    }

    /// <summary>Only the displayed choice can spend this receipt. A press racing detach receives the
    /// same denial as a press after Closed. Configuration rechecks a grant against settings in force now.</summary>
    public async Task<Sent> AnswerAsync(long seq, long version, string answer, string? scope = null, string? text = null)
    {
        Sent Closed() => new(seq, Verdict.Denied, "the ask is no longer open");
        if (!live.TryGetValue((seq, version), out var pending) || pending.Take.Ended.IsCancellationRequested)
            return Closed();
        if (closing) return new(seq, Verdict.Denied, "the window is quitting");
        var attrs = Attrs.None.With("answer", answer);
        if (answer == "always" && scope is not null)
        {
            using var body = JsonDocument.Parse(pending.Take.Message.Message.Body);
            if (!body.RootElement.GetProperty("always").TryGetProperty(scope, out _))
                return new(seq, Verdict.Denied, "the ask did not offer that scope");
            attrs = attrs.With("scope", scope);
        }
        else if (answer is not ("once" or "refuse") || scope is not null)
            return new(seq, Verdict.Denied, "the ask did not offer that answer");

        var reply = new Message(ConfigurationService.Answer, Services.Window) { Attrs = attrs, Text = text };
        try
        {
            var sent = await window.Acknowledge(pending.Take.Receipt, reply).ConfigureAwait(false);
            if (sent.Verdict == Verdict.Admitted) pending.Done.TrySetResult();
            return sent;
        }
        catch (ObjectDisposedException)
        {
            // Detach closes the handle immediately. Only the kernel processing its leave
            // fires Ended, which wakes the hold and removes this particular version.
            return Closed();
        }
    }

    /// <summary>Refuse new presses at quit. Keep taking and renewing until the runtime's bounded shutdown finishes.</summary>
    public async Task CloseAsync(Task runtimeClosed)
    {
        closing = true;
        try { await runtimeClosed.ConfigureAwait(false); }
        finally { await window.DisposeAsync().ConfigureAwait(false); }
    }
}
