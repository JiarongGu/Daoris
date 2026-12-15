using System.Collections.Concurrent;
using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>A live card (note 46). Its version is unique to this take. Remove it when Closed completes,
/// including on kernel shutdown. The kernel interrupts every held take at stop, so this signal
/// does not depend on another clock tick or lease renewal.</summary>
public sealed record WindowAsk(Stored Message, long Version, Task Closed);

/// <summary>The live reader and the receipt reader accept the same publisher,
/// gate ask, held input and offered choices, including across kernel runs.</summary>
public sealed record WindowCard(Message Request, Stored Held, WindowCard.Options Choices)
{
    public sealed record Options(string Kind, string Subject, string[] Doors, string? Once, string? Refuse,
        Dictionary<string, string>? Always, string? Session);

    public static RequestSelection Selection { get; } = new(
        Attrs.None.With(Services.Attr, Services.Config), ConfigurationService.Ask,
        ConfigurationService.Answer, "$.session", 8, (history, link) => Read(history, link) is not null);

    public static WindowCard? Read(IRequestHistory history, RequestLink link)
    {
        if (history.Get(link.Seq)?.Message is not { } request ||
            history.Get(link.Ask)?.Message is not { Re: long input } gate ||
            history.Get(input) is not { } held || gate.Subject != request.Subject) return null;
        try
        {
            var offered = JsonSerializer.Deserialize<Options>(request.Body, JsonSerializerOptions.Web);
            if (offered is not { Kind.Length: > 0, Subject: not null, Doors: not null } ||
                offered.Doors.Any(d => d is null) || offered.Kind != held.Message.Kind ||
                offered.Subject != held.Message.Subject || offered.Subject != gate.Subject) return null;
            if (offered.Once is null && offered.Refuse is null && offered.Always is not { Count: > 0 }) return null;
            return new(request, held, offered);
        }
        catch (JsonException) { return null; }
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

                // The queue kind is shared. Giving back restores the deadline.
                // Never retake this group's copy, even if another reader holds
                // the question past that deadline.
                if (!window.Matches(WindowCard.Selection, read))
                {
                    try { await window.GiveBack(read.Receipt, DateTimeOffset.MaxValue).ConfigureAwait(false); }
                    catch (ObjectDisposedException) when (closeReason is not null) { return; }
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

    /// <summary>Only the displayed choice can spend this receipt. A press racing detach receives the
    /// same denial as a press after Closed. Configuration rechecks a grant against settings in force now.</summary>
    public async Task<Sent> AnswerAsync(long seq, long version, string answer, string? scope = null, string? text = null)
    {
        Sent Closed() => new(seq, Verdict.Denied, "the ask is no longer open");
        if (!live.TryGetValue((seq, version), out var pending) || pending.Take.Ended.IsCancellationRequested)
            return Closed();
        if (closeReason is { } reason) return new(seq, Verdict.Denied, reason);
        var attrs = Attrs.None.With("answer", answer);
        if (answer == "always" && scope is not null)
        {
            using var body = JsonDocument.Parse(pending.Take.Message.Message.Body);
            if (!body.RootElement.TryGetProperty("always", out var scopes) ||
                scopes.ValueKind != JsonValueKind.Object || !scopes.TryGetProperty(scope, out _))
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

    /// <summary>Refuse new presses with the cause of closing. Keep taking and renewing until the runtime's bounded shutdown finishes.</summary>
    public async Task CloseAsync(Task runtimeClosed, string reason = "the window is closing")
    {
        closeReason = reason;
        try { await runtimeClosed.ConfigureAwait(false); }
        finally { await window.DisposeAsync().ConfigureAwait(false); }
    }
}
