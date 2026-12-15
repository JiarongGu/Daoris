using System.Collections.Concurrent;
using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>A live card (note 46). Its version is unique to this take. Remove it when Closed completes,
/// including on kernel shutdown. The kernel interrupts every held take at stop, so this signal
/// does not depend on another clock tick or lease renewal.</summary>
public sealed record WindowAsk(Stored Message, long Version, Task Closed);

/// <summary>The choices shown and the answers accepted are the same pairs.</summary>
public sealed record WindowCard(string Kind, string Subject, string[] Doors, bool Once, bool Refuse,
    string[]? Always, string? Session, long Held, string Input, bool DeliversRefusalReason,
    Dictionary<string, Declaration>? Declarations)
{
    public static WindowCard Read(Message request) => JsonSerializer.Deserialize<WindowCard>(request.Body, JsonSerializerOptions.Web)!;

    public IEnumerable<(string Answer, string? Scope)> Offered()
    {
        if (Once) yield return ("once", null);
        if (Refuse) yield return ("refuse", null);
        foreach (var scope in Always ?? []) yield return ("always", scope);
    }
}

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
    volatile string? closeReason;

    WindowAsks(Handle window, TimeSpan lease, TimeProvider clock) =>
        (this.window, this.clock, renewal) = (window, clock, lease / 2);

    /// <summary>Join before opening the runtime. No person's wait holds up another take.</summary>
    public static async Task<WindowAsks> OpenAsync(Handle window, TimeSpan lease, TimeProvider clock)
    {
        await window.DeclareAndJoinAsync(Group, [ConfigurationService.Ask], int.MaxValue, lease).ConfigureAwait(false);
        return new(window, lease, clock);
    }

    /// <summary>Only the watch advances its cursor. Take and offer cards independently
    /// so even a slow Row callback cannot spend a recovered question's lease. Only the watch
    /// waits for the runtime to claim its receipts.</summary>
    public async Task RunAsync(Action<WindowAsk> offer, Action<Read> other, WindowWatch? watch = null, Task? watchAfter = null)
    {
        if (Interlocked.Exchange(ref started, 1) != 0) throw new InvalidOperationException("the window reader has already started");
        var holding = new List<Task>();
        async Task FollowAsync(WindowWatch rows, Task taking)
        {
            if (watchAfter is not null)
            {
                // A failed open detaches the handle without starting history.
                if (await Task.WhenAny(taking, watchAfter).ConfigureAwait(false) == taking) return;
                await watchAfter.ConfigureAwait(false);
            }
            var through = await window.DeclareAndJoinAsync(Watch, rows.Kinds, fromStart: true).ConfigureAwait(false);
            while (await window.ReadThroughAsync(Watch, through).ConfigureAwait(false) is { } row) rows.Row(row);
            rows.CaughtUp(through);
            while (await window.ReadAsync(watches: true).ConfigureAwait(false) is { } row)
                (row.Group == Watch ? rows.Row : other)(row);
        }

        async Task TakeAsync()
        {
            while (await window.ReadAsync(watches: watch is null ? null : false).ConfigureAwait(false) is { } read)
            {
                if (read is not { Group: Group, Request: true, Message.Message.Kind: ConfigurationService.Ask })
                {
                    other(read);
                    continue;
                }

                var pending = new Pending(read, new(TaskCreationOptions.RunContinuationsAsynchronously));
                live[(read.Message.Seq, read.Receipt)] = pending;
                var closed = HoldAsync(pending);
                holding.RemoveAll(t => t.IsCompletedSuccessfully);
                holding.Add(closed);
                if (closeReason is null && !read.Ended.IsCancellationRequested) offer(new(read.Message, read.Receipt, closed));
            }
        }

        var taking = TakeAsync();
        Task[] readers = watch is null ? [taking] : [taking, FollowAsync(watch, taking)];
        await Task.WhenAny(readers).ConfigureAwait(false);
        // Detach first so a failed callback wakes the other read and every renewal.
        await window.DisposeAsync().ConfigureAwait(false);
        try { await Task.WhenAll(readers).ConfigureAwait(false); }
        finally { await Task.WhenAll(holding).ConfigureAwait(false); }
    }

    async Task HoldAsync(Pending pending)
    {
        var (take, done) = pending;
        using var ended = take.Ended.Register(() => done.TrySetResult());
        try
        {
            for (var wait = take.RenewAfter(clock.GetUtcNow()); !done.Task.IsCompleted; wait = renewal)
            {
                try { await done.Task.WaitAsync(wait, clock).ConfigureAwait(false); }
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

    Pending? Open(long seq, long version) => live.TryGetValue((seq, version), out var pending)
        && !pending.Take.Ended.IsCancellationRequested && !pending.Done.Task.IsCompleted ? pending : null;

    public bool IsOpen(long seq, long version) => Open(seq, version) is not null;

    /// <summary>Only the displayed choice can spend this receipt. A press racing detach receives the
    /// same denial as a press after Closed. Configuration rechecks a grant against settings in force now.</summary>
    public async Task<Sent> AnswerAsync(long seq, long version, string answer, string? scope = null, string? text = null)
    {
        Sent Closed() => new(seq, Verdict.Denied, "the ask is no longer open");
        if (Open(seq, version) is not { } pending) return Closed();
        if (closeReason is { } reason) return new(seq, Verdict.Denied, reason);
        if (!WindowCard.Read(pending.Take.Message.Message).Offered().Contains((answer, scope)))
            return new(seq, Verdict.Denied, "the ask did not offer that answer");
        var attrs = Attrs.None.With("answer", answer);
        if (scope is not null) attrs = attrs.With("scope", scope);
        var reply = new Message(ConfigurationService.Answer, Services.Window) { Attrs = attrs, Text = text };
        try
        {
            var sent = await window.Acknowledge(pending.Take.Receipt, reply).ConfigureAwait(false);
            if (sent.Verdict == Verdict.Admitted) pending.Done.TrySetResult();
            return sent;
        }
        catch (Exception e) when (window.IsTransient(e)) { return new(seq, Verdict.Denied, e.Message); }
        catch (ObjectDisposedException)
        {
            // Detach closes the handle immediately. Only the kernel processing its leave
            // fires Ended, which wakes the hold and removes this particular version.
            return Closed();
        }
    }

    /// <summary>Refuse new presses with the cause of closing. Keep taking and renewing until the runtime's bounded shutdown finishes.</summary>
    public async Task CloseAsync(Task runtimeClosed, string reason = "the window is closing")
    {
        closeReason = reason;
        try { await runtimeClosed.ConfigureAwait(false); }
        finally { await window.DisposeAsync().ConfigureAwait(false); }
    }
}
