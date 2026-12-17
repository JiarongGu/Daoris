using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Views;
using OpenRequest = Daoris.Views.OpenRequest;

namespace Daoris.Host;

/// <summary>Local operations and presses that have yet to commit share the seat's
/// lifetime. A committed key can also be retried from a different seat.</summary>
sealed class SeatOperations
{
    readonly ConcurrentDictionary<string, (string Row, string Verb)> keys = new();
    public readonly FolderPicker Picker = new();
    public readonly CommandHistory Commands = new();

    public bool Bind(PressRequest press)
    {
        // A load sample has no result to rejoin. Respect an existing binding without retaining every poll.
        if (press is { Row: "home", Verb: "load" }) return !keys.ContainsKey(press.OperationId);
        var act = (press.Row, press.Verb);
        return keys.GetOrAdd(press.OperationId, act) == act;
    }
}

/// <summary>The dialog belongs to the page, across replacements of the
/// record reader. A new press can join a dialog with its own retry key.</summary>
sealed class FolderPicker
{
    readonly Lock gate = new();
    string? current;
    Task<string?>? active;

    public Task<string?> Choose(string id, Func<Task<string?>> pick)
    {
        lock (gate)
        {
            if (active is null || active.IsCompleted && (id != current || !active.IsCompletedSuccessfully))
                active = pick();
            current = id;
            return active;
        }
    }
}

/// <summary>One connection to the record. Only the window reader touches the watch or
/// takes a card. The feed schedules paints and stops listening when Closing fires.</summary>
public sealed class HostWindow
{
    readonly Handle window;
    readonly WindowAsks asks;
    readonly SeatOperations operations;
    readonly IStore store;
    readonly ViewService views;
    ProviderAccounts? Accounts { get; init; }
    internal RuntimeService? Sessions { private get; set; }
    internal Admission.AdmissionService? Admission { private get; set; }
    string? Home { get; init; }
    readonly TimeProvider clock;
    readonly TimeSpan lease;
    readonly Channel<WindowAsk> cards = Channel.CreateUnbounded<WindowAsk>();
    internal volatile bool Restarting;
    string ClosingAction => Restarting ? "restarting" : "quitting";
    string CloseReason => $"the window is {ClosingAction}";

    HostWindow(Handle window, ViewService views, WindowAsks asks, CancellationToken closing,
        TimeProvider clock, TimeSpan lease, SeatOperations operations, IStore store)
    {
        this.operations = operations;
        this.store = store;
        this.window = window;
        this.views = views;
        this.asks = asks;
        this.clock = clock;
        this.lease = lease;
        Closing = closing;
        Ready = views.Ready.WaitAsync(closing);
    }

    internal static async Task<HostWindow> JoinAsync(Handle window, ViewService views, TimeSpan lease, TimeProvider clock,
        CancellationToken closing, SeatOperations operations, IStore store, CancellationToken until, ProviderAccounts? accounts = null, string? home = null)
    {
        var asks = await WindowAsks.OpenAsync(window, lease, clock, until).ConfigureAwait(false);
        return new HostWindow(window, views, asks, closing, clock, lease, operations, store) { Accounts = accounts, Home = home };
    }

    /// <summary>Ends this listener on quit or restart. Pass this token when waiting for Changed or a card.</summary>
    public CancellationToken Closing { get; }

    /// <summary>A card can close while it is queued. Its Closed task follows the live take.</summary>
    public ChannelReader<WindowAsk> Asks => cards.Reader;

    public async Task<PressReply> PressAsync(PressRequest press, Func<Task<string?>> pick)
    {
        PressReply Closed() => PressReply.Denied($"views.{ClosingAction}", retryable: Restarting);
        if (Closing.IsCancellationRequested) return Closed();
        if (string.IsNullOrWhiteSpace(press.OperationId) || string.IsNullOrWhiteSpace(press.Row) || string.IsNullOrWhiteSpace(press.Verb))
            return PressReply.Denied("views.invalid");
        if (press.Verb != "answer" && !Ready.IsCompletedSuccessfully) return PressReply.Denied("views.replaying", retryable: true);
        try
        {
            // The kernel returns the first send for a key. Check its envelope
            // before rejoining, including actions sharing a kind (e.g. map edits).
            var prior = store.Find(press.OperationId) is { } first ? store.Get(first.Seq)?.Message : null;
            var edit = views.Navigation(press, retry: prior is not null);
            if (prior is not null && prior != (edit ?? Presses.Request(press, prior.Deadline ?? default).Request)
                || !operations.Bind(press)) return PressReply.Denied("views.operationConflict");
            // Recovery itself can need approval before the initial snapshot.
            if (press.Verb == "answer")
            {
                if (!press.Row.StartsWith("ask/", StringComparison.Ordinal) || !long.TryParse(press.Row.AsSpan(4), out var seq)
                    || press.Row != $"ask/{seq}" || press.Field("answer") is not { } choice) return PressReply.Denied("views.invalid");
                var sent = await asks.AnswerAsync(seq, press.Version, choice, press.Field("scope"), press.Field("text")).ConfigureAwait(false);
                if (sent.Verdict == Verdict.Admitted) return new(Outcome: new("views.pending"), Sequence: sent.Seq);
                return Closing.IsCancellationRequested ? Closed() : !asks.IsOpen(seq, press.Version)
                    ? PressReply.Denied("views.stale") : PressReply.Denied("views.refused", sent.Reason, retryable: true);
            }
            if (edit is not null)
            {
                var sent = await window.SendAsync(edit).ConfigureAwait(false);
                return sent.Verdict == Verdict.Admitted ? new(Sequence: sent.Seq) : PressReply.Denied("views.denied", sent.Reason);
            }
            if (prior is null && views.Unavailable(press) is { } reason) return PressReply.Denied(reason);
            if (press is { Row: "home", Verb: "load" } && Admission is not null)
                return new(Load: MachineView.Of(await Admission.InspectAsync(Closing).ConfigureAwait(false)));
            if (press is { Row: "home", Verb: "disk" })
                return new(Disk: await new CopyClient(window).UsageAsync(clock.GetUtcNow() + lease, Closing).ConfigureAwait(false),
                    ReadAt: clock.GetUtcNow());
            if (press.Row.StartsWith("terminal/", StringComparison.Ordinal) && Sessions is { } sessions)
            {
                var argv = press.Verb == "run" ? Daoris.Admission.ProgramRunner.Arguments(press.Field("text") ?? "") : null;
                if (press.Verb == "run" && argv is null) return PressReply.Denied("terminal.quote");
                if (argv is []) return PressReply.Denied("views.needText");
                return await sessions.TerminalAsync(press.Row[9..], press.OperationId, press.Verb, argv,
                    press.Field("operation"), press.Field("text"), Environment.GetEnvironmentVariable("PATH"), operations.Commands, views.Command, Closing)
                    .ConfigureAwait(false) ? new() : PressReply.Denied("views.stale");
            }
            if (press.Verb == "inspect" && press.Row.StartsWith("session/", StringComparison.Ordinal))
                return await InspectAsync(press).ConfigureAwait(false);
            if (press is { Row: "accounts", Verb: "casting" } && Accounts is not null)
            {
                if (press.Field("scope") is not { } scope || press.Payload is not { ValueKind: JsonValueKind.Object } payload ||
                    !payload.TryGetProperty("value", out var value) ||
                    value.Deserialize<RoleCast>(Messages.Json) is not { Cast: not null, Next: not null } role ||
                    role.Next.Any(c => c is null)) return PressReply.Denied("views.invalid");
                return new(Casting: Accounts.Judge(scope, press.Field("workspace"), role, press.OperationId));
            }
            if (press.Row == "accounts")
                return Accounts?.Press(press.Verb, press.OperationId, press.Field("provider"), press.Field("account"), press.Field("operation")) == true
                    ? new() : PressReply.Denied("views.stale");
            if (press is { Row: "home", Verb: "impact" } && press.Field("repository") is { Length: > 0 } repo)
                return new(Impact: views.Preview(repo, press.Field("workspace"), press.Field("text") ?? ""));
            if (press is { Row: "home", Verb: "folder" })
            {
                var path = await operations.Picker.Choose(press.OperationId, pick).WaitAsync(Closing).ConfigureAwait(false);
                // Dismissing a dialog ends the pending press without changing
                // the draft or leaving a message, including on a keyed retry.
                if (path is null) return new();
                var stat = await new HalClient(window).StatAsync(path, clock.GetUtcNow() + lease, cancel: Closing).ConfigureAwait(false);
                if (Closing.IsCancellationRequested) return Closed();
                return stat.Value?.Folder == true ? new(Folder: path) : PressReply.Denied("views.badFolder", stat.Reason);
            }
            var (request, error) = Presses.Request(press, clock.GetUtcNow() + lease);
            if (error is not null) return error;
            var answer = await CallAsync(request!).ConfigureAwait(false);
            var reply = answer.Reply is null && Closing.IsCancellationRequested ? Closed() : Presses.Reply(press, answer);
            if (reply.TaskId is { } task && press.Verb is "open" or "retrospective")
                await views.TaskAvailable(task).WaitAsync(lease, Closing).ConfigureAwait(false);
            if (reply.History is { } page)
            {
                var saved = await window.SendAsync(HistoryBookmark.Visit(press, page)).ConfigureAwait(false);
                if (saved.Verdict != Verdict.Admitted) return PressReply.Denied("views.denied", saved.Reason, retryable: true);
            }
            return reply;
        }
        catch (Exception e) when (Closing.IsCancellationRequested && e is ObjectDisposedException or OperationCanceledException)
        {
            return Closed();
        }
        catch (Exception e) when (e is ArgumentException or IOException or InvalidOperationException or JsonException or CopyRefusedException or HalFault
            or TimeoutException or OperationCanceledException)
        {
            return PressReply.Denied("views.unavailable", e.Message, retryable: true);
        }
    }

    async Task<PressReply> InspectAsync(PressRequest press)
    {
        if (press.Payload?.Deserialize<CopyRead>(Messages.Json) is not { Path: not null, Offset: >= 0 } read)
            return PressReply.Denied("views.invalid");
        long? observation = long.TryParse(press.Field("observation"), out var seq) ? seq : null;
        if (views.Inspect(press.Row, read, observation) is not { } pane) return PressReply.Denied("views.stale");
        if (pane.Reply is not null) return pane.Reply;
        var source = pane.Source;
        var now = clock.GetUtcNow();
        var copies = new CopyClient(window);
        if (read.Mode == "artifact")
        {
            if (pane.Artifact is not { } output) return PressReply.Denied("inspect.missing");
            if (output.Kept is null) return PaneView.Recorded(output, read.Offset);
            if (Home is null || output.Blob is null) return PressReply.Denied("inspect.missing");
            var result = await copies.BrowseAsync(new(Home, null, null, null, read with { Path = output.Kept }, output.Blob),
                now + lease, Closing).ConfigureAwait(false);
            return PaneView.Project(result);
        }
        if (read.Mode is not ("file" or "changes" or "committed" or "preview")) return PressReply.Denied("views.invalid");
        var page = await copies.BrowseAsync(new(source.Folder, source.Lease,
            source.FolderIdentity, pane.Destination, read), now + lease, Closing).ConfigureAwait(false);
        return PaneView.Project(page, pane.Observed) with { ReadAt = now };
    }

    /// <summary>Read the runtime's current model window only on disclosure. A trim
    /// can change it without changing any of the person's conversation entries.</summary>
    public async Task<ContextReply> ContextAsync(ContextRequest request)
    {
        var answer = await CallAsync(new Message(RuntimeProtocol.Context, request.Session)
        {
            Request = true, Deadline = clock.GetUtcNow() + lease,
        }).ConfigureAwait(false);
        if (answer.Reply?.Message is { Kind: RuntimeProtocol.ContextShown } reply)
            return ContextReply.Read(reply.Body);
        return new([], [], 0, null, Closing.IsCancellationRequested
            ? new(new($"views.{ClosingAction}"))
            : new(new("views.refused"), answer.Reply?.Message.Text ?? answer.Reason));
    }

    /// <summary>Listen for cards immediately. The page can open its place once replay completes.</summary>
    public Task Ready { get; }

    public Task Changed => views.Changed;
    public ChangeMsg? Paint() => views.Paint();

    public (SnapshotMsg? Snapshot, Refusal? Refusal) Open(OpenRequest request)
    {
        if (Closing.IsCancellationRequested) return (null, new(new($"views.{ClosingAction}")));
        return Ready.IsCompletedSuccessfully ? (views.Open(request), null) : (null, new(new("views.replaying")));
    }

    internal async Task ReadAsync(Task? recovered = null, RecordWatch? watch = null)
    {
        void Offer(WindowAsk card)
        {
            var session = Permission.Live(card).Session!;
            views.Card(session, true);
            async Task Close()
            {
                try { await card.Closed.ConfigureAwait(false); }
                finally { views.Card(session, false); }
            }
            cards.Writer.TryWrite(card with { Closed = Close() });
        }
        try { await asks.RunAsync(Offer, watch ?? views.Watch, recovered).ConfigureAwait(false); }
        // A detached replay throws instead of giving CaughtUp a partial history.
        catch (ObjectDisposedException) when (Closing.IsCancellationRequested && !views.Ready.IsCompleted) { }
        finally { cards.Writer.TryComplete(); }
    }

    internal Task CloseAsync(Task runtimeClosed) => asks.CloseAsync(runtimeClosed, CloseReason);

    // A committed request belongs to its key. Cancelling the caller here would withdraw it
    // from the kernel, even when the next window should be able to rejoin it.
    internal async Task<Answer> CallAsync(Message request)
    {
        if (!Closing.IsCancellationRequested)
        {
            try
            {
                var answer = await window.CallAsync(request).ConfigureAwait(false);
                return answer.Word == Kinds.Interrupted && Closing.IsCancellationRequested ? answer with { Reason = CloseReason } : answer;
            }
            catch (ObjectDisposedException) when (Closing.IsCancellationRequested) { }
        }
        return new Answer(0, null, Kinds.Refused, CloseReason, null);
    }
}
