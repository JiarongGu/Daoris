using Daoris.Hal.Protocol;
using Daoris.Runtime;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude;

sealed class ClaudeRun(Protocol initial, string? seed, bool warm, Card card, IRunSink sink, IMachine machine,
    ProgramStarted program, TimeProvider clock, ICapture? capture) : StreamRun(sink, machine, program, clock)
{
    Protocol state = initial;
    bool interrupted;

    protected override void Sending(string line) => capture?.Sending(line);
    protected override void Received(string line, bool stdout) => capture?.Received(line, stdout);

    protected override void Initialize()
    {
        capture?.Close = Close;
        var id = Guid.NewGuid().ToString();
        state = state with { Awaiting = state.Awaiting.Add(id, new Control.Initialize()) };
        Send(Codec.Initialize(id));
    }

    protected override void Turn(int turn, Entry input)
    {
        if (state.Turn != null) throw new InvalidOperationException("a turn is already open");
        var uuid = Guid.NewGuid().ToString();
        state = state with { Turn = new(turn, uuid) };
        interrupted = false;
        Send(Codec.User(state.SessionId, uuid, string.IsNullOrEmpty(seed) ? input.Text : seed + "\n\n" + input.Text));
        seed = null;
    }

    protected override void Say(int turn, Entry message) => Publish(new SayNotTaken(message.N));

    protected override void Interrupt(int? number)
    {
        if (interrupted || state.Turn is not { } turn || number != null && number != turn.Number) return;
        interrupted = true;
        var id = Guid.NewGuid().ToString();
        state = state with { Awaiting = state.Awaiting.Add(id, new Control.Interrupt(turn.InputUuid)) };
        Send(Codec.Interrupt(id));
    }

    protected override void Decide(ActId act, bool allow, string? reason)
    {
        if (Pending(act, RequestKind.Permission) is not { } request) return;
        var turn = state.Turn!;
        var use = turn.Open[act.Id];
        if (!allow) state = state with { Turn = turn with { Open = turn.Open.SetItem(act.Id, use with { Refused = true }) } };
        Answer(request, Codec.Permission(request, use, allow, reason));
    }

    protected override void Result(ActId act, ActEnd end, string text)
    {
        if (Pending(act, RequestKind.CallTool) is { } request) Answer(request, Codec.Result(request, end, text));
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
            var hold = use.Class != ActClass.Door && (capture?.Hold(request, use.Name) ?? card.Caught(use.Class) == Catch.Decided);
            if (!hold)
                Answer(request, Codec.Permission(request, use, true, null));
            return;
        }
        Answer(request, Codec.Answer(request, state.Doors));
    }

    protected override void Read(string? line, string loss)
    {
        var read = Codec.Read(state, line);
        state = read.State;
        if (read.Initialized is { } session) Publish(new Ready(session, Tree));
        if (read.Request is { } request) Request(request);
        foreach (var report in read.Reports) Publish(report);
        if (read.EndOfStream || read.ControlError != null) Lost(read.ControlError ?? loss, warm);
    }
}
