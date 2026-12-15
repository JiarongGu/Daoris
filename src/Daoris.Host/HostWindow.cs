using System.Threading.Channels;
using Daoris.Configuration;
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
    readonly Channel<WindowAsk> cards = Channel.CreateUnbounded<WindowAsk>();
    readonly Lock gate = new();
    internal bool Restarting { private get; set; }
    string ClosingAction => Restarting ? "restarting" : "quitting";
    string CloseReason => $"the window is {ClosingAction}";

    OpenRequest place;

    HostWindow(Handle window, WindowAsks asks, ViewService views, OpenRequest place, CancellationToken closing)
    {
        this.window = window;
        this.asks = asks;
        this.views = views;
        this.place = place;
        Closing = closing;
        Initial = SnapshotAsync();
    }

    internal static async Task<HostWindow> JoinAsync(Handle window, TimeSpan lease, TimeProvider clock,
        Func<long, Answer?> ending, OpenRequest place, CancellationToken closing)
    {
        var asks = await WindowAsks.OpenAsync(window, lease, clock).ConfigureAwait(false);
        return new HostWindow(window, asks, new ViewService(ending), place, closing);
    }

    /// <summary>Ends this listener on quit or restart. Pass this token when waiting for Changed or a card.</summary>
    public CancellationToken Closing { get; }

    /// <summary>A card can close while it is queued. Its Closed task follows the live take.</summary>
    public ChannelReader<WindowAsk> Asks => cards.Reader;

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
            if (!Initial.IsCompletedSuccessfully) return (null, new(new("views.replaying")));
            var snapshot = views.Open(request);
            place = request;
            return (snapshot, null);
        }
    }

    internal async Task ReadAsync()
    {
        // A synchronous replay callback must not delay publishing the card reader.
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try { await asks.RunAsync(a => cards.Writer.TryWrite(a), _ => { }, views.Watch).ConfigureAwait(false); }
        // A detached replay throws instead of giving CaughtUp a partial history.
        catch (ObjectDisposedException) when (Closing.IsCancellationRequested && !views.Ready.IsCompleted) { }
        finally { cards.Writer.TryComplete(); }
    }

    async Task<SnapshotMsg> SnapshotAsync()
    {
        await views.Ready.WaitAsync(Closing).ConfigureAwait(false);
        return views.Open(Place);
    }

    internal Task CloseAsync(Task runtimeClosed) => asks.CloseAsync(runtimeClosed);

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
