using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Commands;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Views;
using OpenRequest = Daoris.Views.OpenRequest;

namespace Daoris.Host;

/// <summary>Local operations and presses that have yet to commit share the seat's
/// lifetime. A committed key can also be retried from a different seat. Each message a
/// press sends names the seat the entry started (note 53), never one its payload names.</summary>
sealed class SeatOperations(PressSeat seat)
{
    readonly ConcurrentDictionary<string, (string Row, string Verb)> keys = new();
    readonly ConcurrentDictionary<string, Task<PressReply>> underway = new();
    public readonly FolderPicker Picker = new();
    public readonly Uploads Uploads = new();
    public readonly CommandHistory Commands = new();
    public PressSeat Seat => seat;

    public Message Seated(Message message, Value? name = null) =>
        message with { Attrs = message.Attrs.With(Services.SeatAttr, name ?? Value.Of(Services.Name(seat))) };

    /// <summary>A page can load again while the host still works on what the last one pressed. It finds the same work here, before the record can show it.</summary>
    public Task<PressReply>? Underway(string id) => underway.GetValueOrDefault(id);

    public async Task<PressReply> FollowAsync(string id, Func<Task<PressReply>> act)
    {
        var told = new TaskCompletionSource<PressReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        // A retry shares the key with the attempt it repeats. Whoever asks joins the first.
        var first = underway.TryAdd(id, told.Task);
        try
        {
            var reply = await act().ConfigureAwait(false);
            told.SetResult(reply);
            return reply;
        }
        catch (Exception fault)
        {
            told.SetException(fault);
            _ = told.Task.Exception;
            throw;
        }
        finally { if (first) underway.TryRemove(id, out _); }
    }

    public (Message? Edit, string? Refusal) Check(PressRequest press, IStore store, ViewService views)
    {
        // The kernel returns the first send for a key. Compare the envelope even
        // for edits sharing a route, then check the offer only for a new request.
        // Compare with what this window sent: an interceptor may have changed it since.
        // A retry from the other seat rejoins the first send, which keeps its own seat.
        var prior = store.Find(press.OperationId) is { } first ? store.Get(first.Seq)?.Written : null;
        var edit = views.Navigation(press, retry: prior is not null);
        if (prior is not null && (edit ?? Presses.Request(press, prior.Deadline ?? default).Request) is var again
            && (again is null || prior != (prior.Attrs[Services.SeatAttr] is { } was ? Seated(again, was) : again))
            || !Bind(press)) return (null, "views.operationConflict");
        return (edit, prior is null && edit is null && press.Verb != "answer" ? views.Unavailable(press) : null);
    }

    bool Bind(PressRequest press)
    {
        // A draft preview or a search has no result to rejoin. It still respects existing bindings.
        if (press is { Row: "home", Verb: "impact" } or { Row: "sessions", Verb: "find" }) return !keys.ContainsKey(press.OperationId);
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
    readonly CopyClient copies;
    ProviderAccounts? Accounts { get; init; }
    internal RuntimeService? Sessions { private get; set; }
    internal Admission.AdmissionService? Admission { private get; set; }
    internal ExtensionService? Extensions { private get; set; }
    /// <summary>How the system this start stands on spells its folders. A seat reads a chosen folder with it.</summary>
    public IPaths Paths { get; }
    string? Home { get; init; }
    readonly TimeProvider clock;
    readonly TimeSpan lease;
    // Installing a plugin starts each of its programs, and one alone may take a whole lease to answer. This is the plugin service's own.
    static readonly TimeSpan Installing = TimeSpan.FromMinutes(10);
    readonly Channel<WindowAsk> cards = Channel.CreateUnbounded<WindowAsk>();
    internal volatile bool Restarting;
    string ClosingAction => Restarting ? "restarting" : "quitting";
    string CloseReason => $"the window is {ClosingAction}";

    HostWindow(Handle window, ViewService views, WindowAsks asks, CancellationToken closing,
        TimeProvider clock, TimeSpan lease, SeatOperations operations, IStore store, IPaths paths)
    {
        Paths = paths;
        copies = new(window, paths.Portable);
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
        CancellationToken closing, SeatOperations operations, IStore store, CancellationToken until, IPaths paths, ProviderAccounts? accounts = null,
        string? home = null)
    {
        var asks = await WindowAsks.OpenAsync(window, operations.Seat, lease, clock, until).ConfigureAwait(false);
        return new HostWindow(window, views, asks, closing, clock, lease, operations, store, paths)
            { Accounts = accounts, Home = home };
    }

    /// <summary>Ends this listener on quit or restart. Pass this token when waiting for Changed or a card.</summary>
    public CancellationToken Closing { get; }

    /// <summary>A card can close while it is queued. Its Closed task follows the live take.</summary>
    public ChannelReader<WindowAsk> Asks => cards.Reader;

    PressReply Closed() => PressReply.Denied($"views.{ClosingAction}", retryable: Restarting);

    public async Task<PressReply> PressAsync(PressRequest press, Func<Task<string?>> pick)
    {
        if (Closing.IsCancellationRequested) return Closed();
        if (string.IsNullOrWhiteSpace(press.OperationId) || string.IsNullOrWhiteSpace(press.Row) || string.IsNullOrWhiteSpace(press.Verb))
            return PressReply.Denied("views.invalid");
        if (press.Verb != "answer" && !Ready.IsCompletedSuccessfully) return PressReply.Denied("views.replaying", retryable: true);
        try
        {
            if (press.Rejoin == true) return await RejoinAsync(press).ConfigureAwait(false);
            var (edit, refusal) = operations.Check(press, store, views);
            return refusal is null ? await operations.FollowAsync(press.OperationId, () => DispatchAsync(press, edit, pick)).ConfigureAwait(false)
                : PressReply.Denied(refusal);
        }
        catch (Exception e) when (Closing.IsCancellationRequested && e is ObjectDisposedException or OperationCanceledException)
        {
            return Closed();
        }
        catch (Exception e) when (Unavailable(e))
        {
            return PressReply.Denied("views.unavailable", e.Message, retryable: true);
        }
    }

    /// <summary>What became of a press whose window closed before it heard. The record keeps every request under its key with the answer it got, so this
    /// reads it or waits for it with the same request. A key the record does not hold was never sent, and nothing is sent for it here: whether to send
    /// those words now is the person's to say.</summary>
    async Task<PressReply> RejoinAsync(PressRequest press)
    {
        if (operations.Underway(press.OperationId) is { } running) return await running.WaitAsync(Closing).ConfigureAwait(false);
        if (store.Find(press.OperationId) is not { } first || store.Get(first.Seq)?.Written is not { } sent) return new() { Unsent = true };
        if (sent.Attrs[Services.SeatAttr] is null) return PressReply.Denied("views.operationConflict");
        if (first.Verdict is Verdict.Denied or Verdict.Unread) return PressReply.Denied("views.denied", first.Reason);
        if (!sent.Request) return new(Sequence: first.Seq);
        return await AnsweredAsync(press, await CallAsync(sent with { Deadline = clock.GetUtcNow() + lease }).ConfigureAwait(false)).ConfigureAwait(false);
    }

    static bool Unavailable(Exception e) => e is ArgumentException or IOException or InvalidOperationException or JsonException
        or CopyRefusedException or HalFault or TimeoutException or OperationCanceledException;

    async Task<PressReply> DispatchAsync(PressRequest press, Message? edit, Func<Task<string?>> pick)
    {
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
            var sent = await window.SendAsync(operations.Seated(edit)).ConfigureAwait(false);
            return sent.Verdict == Verdict.Admitted ? new(Sequence: sent.Seq) : PressReply.Denied("views.denied", sent.Reason);
        }
        if (press is { Row: KeptFile.Attachments, Verb: "keep" or "image" })
            return Home is null ? PressReply.Denied("inspect.missing") : press.Verb == "image"
                ? await HandedFiles.ShowAsync(new(window), Home, press.Field("path"), clock.GetUtcNow() + lease, Closing).ConfigureAwait(false)
                : await operations.Uploads.KeepAsync(press, new(window), Home, clock.GetUtcNow(), lease, Closing).ConfigureAwait(false);
        if (press is { Row: "home", Verb: "disk" })
            return new(Disk: await copies.UsageAsync(clock.GetUtcNow() + lease, Closing).ConfigureAwait(false),
                ReadAt: clock.GetUtcNow());
        if (press.Row.StartsWith("terminal/", StringComparison.Ordinal) && Sessions is { } sessions)
        {
            string[]? argv = null;
            try { if (press.Verb == "run") argv = CommandLine.Program(press.Field("text") ?? ""); }
            // What only a shell can read is a script. The session's own system says which shell, and the card and the terminal show it.
            catch (CommandLineException e) when (e.Fault == LineFault.ShellSyntax) { }
            catch (CommandLineException e)
            {
                return e.Fault == LineFault.NoProgram ? PressReply.Denied("views.needText") : new(Refusal: new(new("terminal.quote",
                    new Dictionary<string, string> { ["quote"] = e.Mark, ["at"] = e.At.ToString(CultureInfo.InvariantCulture) })));
            }
            return await sessions.TerminalAsync(press.Row[9..], press.OperationId, press.Verb, argv,
                press.Field("operation"), press.Field("text"), operations.Commands, views.Command, Closing)
                .ConfigureAwait(false) ? new() : PressReply.Denied("views.stale");
        }
        if (press is { Row: "sessions", Verb: "find" })
        {
            // Older conversations are read from the record. Keep that off the thread that brought the press.
            long? before = press.Value("before") is { ValueKind: JsonValueKind.Number } cursor && cursor.TryGetInt64(out var pos) ? pos : null;
            return new(Recalled: await Task.Run(() => views.Recall(press.Field("text") ?? "", press.Field("project"), before), Closing).ConfigureAwait(false));
        }
        if (press.Verb == "inspect" && (press.Row.StartsWith("session/", StringComparison.Ordinal) || press.Row.StartsWith("task/", StringComparison.Ordinal)))
            return await InspectAsync(press).ConfigureAwait(false);
        if (press is { Row: "accounts", Verb: "casting" } && Accounts is not null)
        {
            if (press.Field("scope") is not { } scope || press.Value("value") is not { } value ||
                value.Deserialize<RoleCast>(Messages.Json) is not { Cast: not null, Next: not null } role ||
                role.Next.Any(c => c is null)) return PressReply.Denied("views.invalid");
            return new(Casting: Accounts.Judge(scope, press.Field("workspace"), role, press.OperationId));
        }
        if (press.Row == "accounts")
            return Accounts?.Book.Press(press.Verb, press.OperationId, press.Field("provider"), press.Field("account"), press.Field("operation"),
                press.Field("method"), press.Field("address")) == true
                ? new() : PressReply.Denied("views.stale");
        if (press.Row == "extensions" && Extensions is not null)
            return await Extensions.PressAsync(press).ConfigureAwait(false);
        if (press is { Row: "home", Verb: "impact" } && press.Field("repository") is { Length: > 0 } repo)
            return new(Impact: views.Preview(repo, press.Field("workspace"), press.Field("text") ?? ""));
        if (press is { Row: "home", Verb: "folder" })
        {
            string? path;
            // A folder named in the press, from the list or typed, opens no dialog. It is looked at like one that was picked.
            if (press.Value("path") is { } named)
                try { path = Paths.Folder(named.ValueKind == JsonValueKind.String ? named.GetString()!.Trim() : ""); }
                catch (ArgumentException) { return PressReply.Denied("console.path"); }
            else path = await operations.Picker.Choose(press.OperationId, pick).WaitAsync(Closing).ConfigureAwait(false);
            // Dismissing a dialog ends the pending press without changing
            // the draft or leaving a message, including on a keyed retry.
            if (path is null) return new();
            var stat = await new HalClient(window).StatAsync(path, clock.GetUtcNow() + lease, cancel: Closing).ConfigureAwait(false);
            if (Closing.IsCancellationRequested) return Closed();
            return stat.Value?.Folder == true ? new(Folder: path) : PressReply.Denied("views.badFolder", stat.Reason);
        }
        var (request, error) = Presses.Request(press, clock.GetUtcNow() + (press.Row == "plugins" ? Installing : lease));
        if (error is not null) return error;
        return await AnsweredAsync(press, await CallAsync(operations.Seated(request!)).ConfigureAwait(false)).ConfigureAwait(false);
    }

    async Task<PressReply> AnsweredAsync(PressRequest press, Answer answer)
    {
        // What is on record goes on without this window. The page keeps its key and the next window asks what became of it.
        var reply = answer.Reply is null && Closing.IsCancellationRequested ? Closed() with { Retryable = Restarting || answer.Seq > 0 } : Presses.Reply(press, answer);
        if (reply.TaskId is { } task && press.Verb is "open" or "retrospective")
            await views.TaskAvailable(task).WaitAsync(lease, Closing).ConfigureAwait(false);
        if (reply.History is { } page)
        {
            var saved = await window.SendAsync(operations.Seated(HistoryBookmark.Visit(press, page))).ConfigureAwait(false);
            if (saved.Verdict != Verdict.Admitted) return PressReply.Denied("views.denied", saved.Reason, retryable: true);
        }
        return reply;
    }

    async Task<PressReply> InspectAsync(PressRequest press)
    {
        if (press.Payload?.Deserialize<CopyRead>(Messages.Json) is not { Path: not null, Offset: >= 0 } read)
            return PressReply.Denied("views.invalid");
        long? observation = long.TryParse(press.Field("observation"), out var seq) ? seq : null;
        if (views.Inspect(press.Row, read, observation, Home) is not { } pane) return PressReply.Denied("views.stale");
        if (pane.Browse is not { } request) return pane.Reply!;
        var now = clock.GetUtcNow();
        var page = await copies.BrowseAsync(request, now + lease, Closing).ConfigureAwait(false);
        return PaneView.Project(page, pane.Observed) with { ReadAt = request.Blob is null ? now : null };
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
            return ContextReply.Read(reply.Body) with { Learned = views.Learned(request.Session) };
        return new([], [], 0, null, Closing.IsCancellationRequested
            ? new(new($"views.{ClosingAction}"))
            : new(new("views.refused"), answer.Reply?.Message.Text ?? answer.Reason));
    }

    /// <summary>Listen for cards immediately. The page can open its place once replay completes.</summary>
    public Task Ready { get; }

    public Task Changed => views.Changed;
    public ChangeMsg? Paint() => views.Paint();

    /// <summary>No fact says how loaded the machine is, or who stands on the bus. Look every two seconds while the page shows either, and never
    /// otherwise.</summary>
    internal async Task WatchLiveAsync(CancellationToken until)
    {
        while (true)
        {
            await views.LiveShown.WaitAsync(until).ConfigureAwait(false);
            await SampleAsync(until).ConfigureAwait(false);
            await Task.Delay(TimeSpan.FromSeconds(2), clock, until).ConfigureAwait(false);
        }
    }

    internal async Task SampleAsync(CancellationToken until)
    {
        if (views.ShowsServices)
            try { views.Services(await window.StandingAsync().WaitAsync(until).ConfigureAwait(false)); }
            catch (Exception e) when (Unavailable(e))
            {
                until.ThrowIfCancellationRequested();   // the window's handle can go while its listener is still leaving
                views.Services(null);
            }
        if (!views.ShowsMachine) return;
        try { views.Machine(Admission is null ? null : MachineView.Of(await Admission.InspectAsync(until).ConfigureAwait(false))); }
        catch (Exception e) when (Unavailable(e) && !until.IsCancellationRequested) { views.Machine(null, new("views.unavailable"), e.Message); }
    }

    public (SnapshotMsg? Snapshot, Refusal? Refusal) Open(OpenRequest request, long? held = null)
    {
        if (Closing.IsCancellationRequested) return (null, new(new($"views.{ClosingAction}")));
        return Ready.IsCompletedSuccessfully ? (views.Open(request, held), null) : (null, new(new("views.replaying")));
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
