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
    Dictionary<string, Declaration>? Declarations, Dictionary<string, Declaration>? Earlier = null, string? Role = null, string? Act = null)
{
    public static WindowCard Read(Message request) => JsonSerializer.Deserialize<WindowCard>(request.Body, JsonSerializerOptions.Web)!;

    public IEnumerable<(string Answer, string? Scope)> Offered()
    {
        if (Once) yield return ("once", null);
        if (Refuse) yield return ("refuse", null);
        foreach (var scope in Always ?? []) yield return ("always", scope);
    }
}

/// <summary>The window's take of configuration cards, including renewal and answers.</summary>
public sealed class WindowAsks
{
    public const string Group = "window.asks";
    public const string Navigation = "window.navigation@1";
    public static Service Member { get; } = new(Services.Window, [Navigation], [], []);

    sealed record Pending(Read Take, TaskCompletionSource Done);
    readonly ConcurrentDictionary<(long Seq, long Version), Pending> live = new();
    readonly Handle window;
    readonly RecordWrites writes;
    readonly string seat;
    int started;
    volatile string? closeReason;
    public bool Closing => closeReason is not null;

    WindowAsks(Handle window, PressSeat seat, TimeSpan lease, TimeProvider clock) =>
        (this.window, this.seat, writes) = (window, Services.Name(seat), new(window, clock, lease, TimeSpan.FromMilliseconds(100)));

    /// <summary>Join before opening the runtime. No person's wait holds up another take. The seat is the host's channel.</summary>
    public static async Task<WindowAsks> OpenAsync(Handle window, PressSeat seat, TimeSpan lease, TimeProvider clock, CancellationToken until = default)
    {
        await window.DeclareAndJoinAsync(Group, [ConfigurationService.Ask], int.MaxValue, lease, until: until).ConfigureAwait(false);
        return new(window, seat, lease, clock);
    }

    /// <summary>Read the card group alone unless the caller also serves other work.
    /// A separate follower always has the watches to itself.</summary>
    public async Task TakeCardsAsync(Action<WindowAsk> offer, Action<Read>? other = null, Func<Handle, Task, Task>? follow = null)
    {
        if (Interlocked.Exchange(ref started, 1) != 0) throw new InvalidOperationException("the window reader has already started");
        var holding = new List<Task>();
        async Task TakeAsync()
        {
            while (await window.ReadAsync(watches: follow is null ? null : false,
                group: other is null ? Group : null).ConfigureAwait(false) is { } read)
            {
                if (read is not { Group: Group, Request: true, Message.Message.Kind: ConfigurationService.Ask })
                {
                    other?.Invoke(read);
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
        Task[] readers = follow is null ? [taking] : [taking, follow(window, taking)];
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
        using var until = CancellationTokenSource.CreateLinkedTokenSource(take.Ended);
        try
        {
            // One renewal that could not be written must not turn a card in a person's hand into one that answers nothing.
            var renewing = writes.RenewAsync(take, until.Token, retry: true, () => done.TrySetResult());
            await done.Task.ConfigureAwait(false);
            await until.CancelAsync().ConfigureAwait(false);
            await renewing.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            // Withdrawal ends the request but its reader still holds the take.
            if (take.Ended.IsCancellationRequested) await writes.RetryAsync(() => window.Acknowledge(take.Receipt)).ConfigureAwait(false);
        }
        catch (Exception e) when (e is InvalidOperationException or RecordWrites.Expired) { }   // detached handle, stopped kernel or a lapsed lease, each ends the take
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
        var attrs = Attrs.None.With("answer", answer).With("author", Runtime.Protocol.RuntimeProtocol.Person).With(Services.SeatAttr, seat);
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
