using Daoris.Hal.Protocol;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude;

sealed partial class ClaudeRun(Protocol initial, string? seed, bool warm, Card card, IRunSink sink, IMachine machine,
    ProgramStarted program, TimeProvider clock, ICapture? capture) : IRun
{
    readonly Lock gate = new();
    readonly TaskCompletionSource opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly List<Report> early = [];
    Protocol state = initial;
    bool ready, interrupted, cancelled, refused;

    public async Task<IRun> Open(CancellationToken ct)
    {
        var id = Guid.NewGuid().ToString();
        state = state with { Awaiting = state.Awaiting.Add(id, new Control.Initialize()) };
        Send(Codec.Initialize(id));
        using var cancellation = ct.Register(() => AbortOpening(true));
        using var deadline = clock.CreateTimer(_ => AbortOpening(false), null, TimeSpan.FromMinutes(1), Timeout.InfiniteTimeSpan);
        lifetime = Serve();
        var first = await Task.WhenAny(opened.Task, lifetime).ConfigureAwait(false);
        await first.ConfigureAwait(false);
        if (cancelled) throw new OperationCanceledException(ct);
        if (refused) throw new MarkRefusedException();
        return this;
    }

    void AbortOpening(bool cancel)
    {
        lock (gate)
        {
            if (ready || Closing) return;
            cancelled = cancel;
            Close(cancel ? "cancelled" : "initialize timed out");
        }
    }

    public Task Turn(int turn, Entry input, CancellationToken ct) => Call(ct, () =>
    {
        if (state.Turn != null) throw new InvalidOperationException("a turn is already open");
        var uuid = Guid.NewGuid().ToString();
        state = state with { Turn = new(turn, uuid) };
        interrupted = false;
        Send(Codec.User(state.SessionId, uuid, string.IsNullOrEmpty(seed) ? input.Text : seed + "\n\n" + input.Text));
        seed = null;
    });

    public Task Say(int turn, Entry message, CancellationToken ct) => Call(ct, () => sink.Report(new SayNotTaken(message.N)));

    public Task Interrupt(int turn, CancellationToken ct) => Call(ct, () =>
    {
        if (state.Turn?.Number == turn) Interrupt();
    });

    void Interrupt()
    {
        if (interrupted || state.Turn is not { } turn) return;
        interrupted = true;
        var id = Guid.NewGuid().ToString();
        state = state with { Awaiting = state.Awaiting.Add(id, new Control.Interrupt(turn.InputUuid)) };
        Send(Codec.Interrupt(id));
    }

    public Task Decide(ActId act, bool allow, string? reason, CancellationToken ct) => Call(ct, () =>
    {
        if (Pending(act, RequestKind.Permission) is not { } request) return;
        var turn = state.Turn!;
        var use = turn.Open[act.Id];
        if (!allow) state = state with { Turn = turn with { Open = turn.Open.SetItem(act.Id, use with { Refused = true }) } };
        Answer(request, Codec.Permission(request, use, allow, reason));
    });

    public Task Result(ActId act, ActEnd end, string text, CancellationToken ct) => Call(ct, () =>
    {
        if (Pending(act, RequestKind.CallTool) is { } request) Answer(request, Codec.Result(request, end, text));
    });

    Task Call(CancellationToken ct, Action call)
    {
        lock (gate)
        {
            ct.ThrowIfCancellationRequested();
            if (!Closing && writeFailure is null) call();
        }
        return Task.CompletedTask;
    }

    Request? Pending(ActId act, RequestKind kind) => act.Run == state.Run && act.Turn == state.Turn?.Number
        ? state.Pending.Values.FirstOrDefault(r => r.Kind == kind && r.ToolUseId == act.Id) : null;

    void Answer(Request request, string line)
    {
        if (ReferenceEquals(state.Pending.GetValueOrDefault(request.Id), request))
            state = state with { Pending = state.Pending.Remove(request.Id) };
        Send(line);
    }

    void Request(Request request)
    {
        if (!request.MustRefuse && request.Kind == RequestKind.CallTool) return;
        if (!request.MustRefuse && request.Kind == RequestKind.Permission)
        {
            var use = state.Turn!.Open[request.ToolUseId!];
            if (use.Class == ActClass.Door || capture is null && card.Caught(use.Class) == Catch.Seen)
                Answer(request, Codec.Permission(request, use, true, null));
            else capture?.Permission(request, use.Name);
            return;
        }
        Answer(request, Codec.Answer(request, state.Doors));
    }

    void Read(string? line, string? loss)
    {
        var read = Codec.Read(state, line);
        if (read.Reply is { Error: { } error } reply && state.Awaiting[reply.RequestId] is Control.Interrupt)
            Close(error);
        state = read.State;
        if (read.Initialized is { } session)
        {
            ready = true;
            sink.Report(new Ready(session, program.Tree));
            foreach (var held in early) Deliver(held);
            early.Clear();
            opened.TrySetResult();
        }
        if (read.Request is { } request) Request(request);
        foreach (var report in read.Reports)
        {
            if (report is RunEnded end) Close(end.Reason);
            else if (ready) Deliver(report);
            else early.Add(report);
        }
        if (read.EndOfStream) Lost(writeFailure ?? loss ?? "end of stream");
        else if (!ready && read.Reply?.Error is { } failure) Lost(failure);
    }

    void Deliver(Report report)
    {
        sink.Report(report);
        if (capture != null && report is LimitHit) Close("limited");
    }

    void Lost(string reason)
    {
        if (Closing) return;
        refused = !ready && warm;
        Close(reason);
    }

    public ValueTask DisposeAsync()
    {
        lock (gate)
        {
            if (!Closing && writeFailure is null)
            {
                Interrupt();
                Close("closed");
            }
        }
        return new(lifetime);
    }
}
