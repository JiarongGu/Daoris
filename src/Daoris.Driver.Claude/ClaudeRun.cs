using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude;

sealed class ClaudeRun(Protocol initial, string? seed, string? effort, Carried setup, IRunSink sink, IMachine machine,
    ProgramStarted program, TimeProvider clock) : StreamRun(sink, machine, program, clock, initial.Resumes)
{
    Protocol state = initial;
    bool interrupted;
    Tier? expects;

    protected override void Initialize() => Ask(new Control.Initialize(), Codec.Initialize);

    void Ask(Control control, Func<string, string> line)
    {
        var id = Guid.NewGuid().ToString();
        state = state with { Awaiting = state.Awaiting.Add(id, control) };
        Send(line(id));
    }

    // An effort other than the one asked is refused, never passed off as it.
    void Opened(Tier? tier)
    {
        expects = tier;
        if (effort is not null && tier is not null && tier.Effort != effort)
            Unsuited($"Claude would run {tier.Model} at {tier.Effort ?? "no"} effort, not {effort}");
        else if (setup.Starts) AskServers();
        else Publish(new Ready(state.SessionId, Tree) { Expects = tier, Brought = setup.Found });
    }

    void AskServers() => Ask(new Control.Servers(), Codec.Servers);

    void Served(JsonElement? status)
    {
        if (status is { } early && Carried.Pending(early) && AskAgain(AskServers)) return;
        Publish(new Ready(state.SessionId, Tree) { Expects = expects, Brought = status is { } now ? setup.Served(now) : setup.Found });
    }

    protected override void SetEffort(string? wanted)
    {
        // A level that cannot be read back could never be told as changed.
        if (state.InForce is not { } now) EffortSettled(false);
        // Opened without a level, it named its default. Opened with one, only a level that is neither that nor the last can be it.
        else MoveEffort(now.Effort, wanted, level => wanted is not null ? level == wanted
            : effort is null ? level == expects?.Effort : level != effort && level != now.Effort);
    }

    protected override void PutEffort(string? level) => Ask(new Control.Effort(), id => Codec.Effort(id, level));

    void Levelled(string? error)
    {
        if (error is null) Ask(new Control.Settings(), Codec.Settings);
        else EffortAnswered(error.Contains("Unsupported control request", StringComparison.Ordinal) ? new() { Unknown = true } : new() { Refused = error });
    }

    protected override void Turn(int turn, Entry input)
    {
        if (state.Turn != null) throw new InvalidOperationException("a turn is already open");
        var uuid = Guid.NewGuid().ToString();
        state = state with { Turn = new(turn, uuid) };
        interrupted = false;
        Send(Codec.User(state.SessionId, uuid, input.AfterPlain(seed), input.Images));
        seed = null;
    }

    protected override void Say(int turn, Entry message) => Publish(new SayNotTaken(message.N));

    protected override void Interrupt(int? number)
    {
        if (interrupted || state.Turn is not { } turn || number != null && number != turn.Number) return;
        interrupted = true;
        Ask(new Control.Interrupt(turn.InputUuid), Codec.Interrupt);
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
        state = state with { Pending = state.Pending.Remove(request.Id) };
        Send(line);
    }

    void Request(Request request)
    {
        if (!request.MustRefuse && request.Kind == RequestKind.CallTool) return;
        if (!request.MustRefuse && request.Kind == RequestKind.Permission)
        {
            // A door is decided at its own call, and a question belongs in the conversation. Any other act waits for Decide.
            var use = state.Turn!.Open[request.ToolUseId!];
            if (use.Class == ActClass.Door) Answer(request, Codec.Permission(request, use, true, null));
            else if (!use.Proposed) Answer(request, Codec.Permission(request, use, false, Codec.AskInWords));
            return;
        }
        Answer(request, Codec.Answer(request, state.Doors));
    }

    protected override void Read(string? line, string loss)
    {
        var read = Codec.Read(state, line);
        state = read.State;
        if (read.Initialized is not null) Ask(new Control.Settings(), Codec.Settings);
        if (read.Levelled is { } levelled) Levelled(levelled.Error);
        if (read.Applied is { } applied)
        {
            if (!Moving) Opened(applied.Tier);
            else if (applied.Tier is { } tier) EffortAnswered(new(tier.Effort));
            else Close("Claude no longer says at what effort it runs");
        }
        if (read.Served is { } served) Served(served.Status);
        if (read.Request is { } request) Request(request);
        foreach (var report in read.Reports) Publish(report);
        // The turn is over by now, so neither its end nor the next message waits for this.
        if (read.Asks is { } parts) Ask(parts, Codec.Context);
        if ((read.Refusal ?? read.ControlError ?? (read.EndOfStream ? loss : null)) is { } why) Lost(why);
    }
}
