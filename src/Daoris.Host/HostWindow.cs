using System.Text.Json;
using System.Threading.Channels;
using Daoris.Runtime;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Views;
using OpenRequest = Daoris.Views.OpenRequest;

namespace Daoris.Host;

/// <summary>One connection to the record. Only the window reader touches the watch or
/// takes a card. The desktop schedules paints and stops listening when Closing fires.</summary>
public sealed class HostWindow
{
    readonly Handle window;
    readonly WindowAsks asks;
    readonly ViewService views;
    readonly TimeProvider clock;
    readonly TimeSpan lease;
    readonly Channel<WindowAsk> cards = Channel.CreateUnbounded<WindowAsk>();
    readonly Lock gate = new();
    internal volatile bool Restarting;
    string ClosingAction => Restarting ? "restarting" : "quitting";
    string CloseReason => $"the window is {ClosingAction}";

    OpenRequest place;

    HostWindow(Handle window, WindowAsks asks, ViewService views, OpenRequest place, CancellationToken closing,
        TimeProvider clock, TimeSpan lease)
    {
        this.window = window;
        this.asks = asks;
        this.views = views;
        this.place = place;
        this.clock = clock;
        this.lease = lease;
        Closing = closing;
        Initial = SnapshotAsync();
    }

    internal static async Task<HostWindow> JoinAsync(Handle window, TimeSpan lease, TimeProvider clock,
        Func<long, Answer?> ending, OpenRequest place, CancellationToken closing)
    {
        var asks = await WindowAsks.OpenAsync(window, lease, clock).ConfigureAwait(false);
        return new HostWindow(window, asks, new ViewService(ending), place, closing, clock, lease);
    }

    /// <summary>Ends this listener on quit or restart. Pass this token when waiting for Changed or a card.</summary>
    public CancellationToken Closing { get; }

    /// <summary>A card can close while it is queued. Its Closed task follows the live take.</summary>
    public ChannelReader<WindowAsk> Asks => cards.Reader;

    public async Task<PressReply> PressAsync(PressRequest press, Func<Task<string?>> pick)
    {
        PressReply Closed() => PressReply.Denied($"views.{ClosingAction}", retryable: Restarting);
        if (Closing.IsCancellationRequested) return Closed();
        if (!Initial.IsCompletedSuccessfully) return PressReply.Denied("views.replaying", retryable: true);
        try
        {
            if (press is { Row: "home", Verb: "folder" })
            {
                var path = await pick().WaitAsync(Closing).ConfigureAwait(false);
                if (path is null) return new(Outcome: new("views.cancelled"));
                var stat = await new HalClient(window).StatAsync(path, clock.GetUtcNow() + lease, cancel: Closing).ConfigureAwait(false);
                if (Closing.IsCancellationRequested) return Closed();
                return stat.Value?.Folder == true ? new(Folder: path) : PressReply.Denied("views.badFolder", stat.Reason);
            }
            var (request, error) = Presses.Request(press, clock.GetUtcNow() + lease);
            if (error is not null) return error;
            var answer = await CallAsync(request!).ConfigureAwait(false);
            return answer.Reply is null && Closing.IsCancellationRequested ? Closed() : Presses.Reply(press, answer);
        }
        catch (Exception e) when (Closing.IsCancellationRequested && e is ObjectDisposedException or OperationCanceledException)
        {
            return Closed();
        }
        catch (Exception e) when (e is ArgumentException or IOException or InvalidOperationException)
        {
            return PressReply.Denied("views.unavailable", e.Message, retryable: true);
        }
    }

    sealed record Choices(string Kind, string Subject, string[] Doors, string? Once, string? Refuse, Dictionary<string, string>? Always);

    public static Permission Describe(WindowAsk card)
    {
        var message = card.Message.Message;
        var asked = JsonSerializer.Deserialize<Choices>(message.Body, Messages.Json)!;
        List<Words> choices = [];
        if (asked.Once is not null) choices.Add(new("once"));
        if (asked.Refuse is not null) choices.Add(new("refuse"));
        if (asked.Always is not null)
            foreach (var scope in asked.Always.Keys)
                choices.Add(new("always", new Dictionary<string, string> { ["scope"] = scope }));
        return new(card.Message.Seq, card.Version, asked.Kind, asked.Subject, asked.Doors, choices, message.Deadline);
    }

    /// <summary>Read the runtime's current model window only on disclosure. A trim
    /// can change it without changing any of the person's conversation entries.</summary>
    public async Task<ContextReply> ContextAsync(ContextRequest request)
    {
        var answer = await CallAsync(new Message(RuntimeService.Context, request.Session)
        {
            Request = true, Deadline = clock.GetUtcNow() + lease,
        }).ConfigureAwait(false);
        if (answer.Reply?.Message is { Kind: RuntimeService.ContextShown } reply)
            return ContextReply.Read(reply.Body);
        return new([], [], 0, null, Closing.IsCancellationRequested
            ? new(new($"views.{ClosingAction}"))
            : new(new("views.refused"), answer.Reply?.Message.Text ?? answer.Reason));
    }

    /// <summary>Listen for cards immediately. The first complete snapshot follows replay.</summary>
    public Task<SnapshotMsg> Initial { get; }

    public Task Changed => views.Changed;
    public ChangeMsg? Paint() => views.Paint();
    internal OpenRequest Place
    {
        get { lock (gate) return place; }
    }

    public (SnapshotMsg? Snapshot, Refusal? Refusal) Open(OpenRequest request)
    {
        lock (gate)
        {
            if (Closing.IsCancellationRequested) return (null, new(new($"views.{ClosingAction}")));
            if (!Initial.IsCompleted) return (null, new(new("views.replaying")));
            Initial.GetAwaiter().GetResult();
            var snapshot = views.Open(request);
            place = request;
            return (snapshot, null);
        }
    }

    internal async Task ReadAsync(Task? recovered = null)
    {
        try { await asks.RunAsync(a => cards.Writer.TryWrite(a), _ => { }, views.Watch, recovered).ConfigureAwait(false); }
        // A detached replay throws instead of giving CaughtUp a partial history.
        catch (ObjectDisposedException) when (Closing.IsCancellationRequested && !views.Ready.IsCompleted) { }
        finally { cards.Writer.TryComplete(); }
    }

    async Task<SnapshotMsg> SnapshotAsync()
    {
        await views.Ready.WaitAsync(Closing).ConfigureAwait(false);
        return views.Open(Place);
    }

    internal Task CloseAsync(Task runtimeClosed) => asks.CloseAsync(runtimeClosed, CloseReason);

    /// <summary>Only the displayed receipt can be spent. Closing takes priority even when
    /// the last card has closed but the desktop has yet to remove it.</summary>
    public async Task<Sent> AnswerAsync(WindowAsk card, string answer, string? scope = null, string? text = null)
    {
        if (!Closing.IsCancellationRequested)
        {
            var sent = await asks.AnswerAsync(card.Message.Seq, card.Version, answer, scope, text).ConfigureAwait(false);
            if (sent.Verdict == Verdict.Admitted || !Closing.IsCancellationRequested) return sent;
        }
        return new Sent(card.Message.Seq, Verdict.Denied, CloseReason);
    }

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
