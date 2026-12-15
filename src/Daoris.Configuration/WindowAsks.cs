using System.Collections.Concurrent;
using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>A live card (note 46). Its version is unique to this take. Remove it when Closed completes.</summary>
public sealed record WindowAsk(Stored Message, long Version, Task Closed);

/// <summary>The window end of configuration's ask protocol. The single window handle also reads the record.</summary>
public sealed class WindowAsks
{
    public const string Group = "window.asks";

    sealed record Pending(Read Take, TaskCompletionSource Done);
    readonly ConcurrentDictionary<(long Seq, long Version), Pending> live = new();
    readonly Handle window;
    readonly TimeProvider clock;
    readonly TimeSpan renewal;
    volatile bool closing;

    WindowAsks(Handle window, TimeSpan lease, TimeProvider clock) =>
        (this.window, this.clock, renewal) = (window, clock, lease / 2);

    /// <summary>Join before opening the runtime. No person's wait holds up another take.</summary>
    public static async Task<WindowAsks> OpenAsync(Handle window, TimeSpan lease, TimeProvider clock)
    {
        await window.DeclareAndJoinAsync(Group, [ConfigurationService.Ask], int.MaxValue, lease).ConfigureAwait(false);
        return new(window, lease, clock);
    }

    /// <summary>Offer only live requests. Pass watches, including replay of the very same message, to the ordinary reader.</summary>
    public async Task RunAsync(Action<WindowAsk> offer, Action<Read> other)
    {
        var holding = new List<Task>();
        while (await window.ReadAsync().ConfigureAwait(false) is { } read)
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
            if (!closing && !read.Ended.IsCancellationRequested) offer(new(read.Message, read.Receipt, closed));
        }
        await Task.WhenAll(holding).ConfigureAwait(false);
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
        catch (ObjectDisposedException) { }   // detaching also ends every take
        finally { live.TryRemove((take.Message.Seq, take.Receipt), out _); }
    }

    /// <summary>Only the displayed choice can spend this receipt. Configuration rechecks a grant against settings in force now.</summary>
    public async Task<Sent> AnswerAsync(long seq, long version, string answer, string? scope = null, string? text = null)
    {
        if (closing || !live.TryGetValue((seq, version), out var pending) || pending.Take.Ended.IsCancellationRequested)
            return new(seq, Verdict.Denied, "the ask is no longer open");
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
        var sent = await window.Acknowledge(pending.Take.Receipt, reply).ConfigureAwait(false);
        if (sent.Verdict == Verdict.Admitted) pending.Done.TrySetResult();
        return sent;
    }

    /// <summary>Refuse new presses at quit. Keep taking and renewing until the runtime's bounded shutdown finishes.</summary>
    public async Task CloseAsync(Task runtimeClosed)
    {
        closing = true;
        try { await runtimeClosed.ConfigureAwait(false); }
        finally { await window.DisposeAsync().ConfigureAwait(false); }
    }
}
