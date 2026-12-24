using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Driver.Acp;

/// <summary>One life of an ACP program: its session, and Daoris's tools beside it.</summary>
/// <param name="system">What the program was started over, which says where it runs.</param>
public sealed class AcpRun(RunStart start, AcpDialect dialect, IRunSink sink, IMachine machine, ProgramEnvironment system, ProgramStarted program, TimeProvider clock)
    : StreamRun(sink, machine, program, clock, false)
{
    /// <summary>How long a program that opened its session without asking for the tools has to ask, before its first turn starts all the same.</summary>
    static readonly TimeSpan Listing = TimeSpan.FromSeconds(5);

    readonly TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    AcpDoors doors = null!;
    AcpSession acp = null!;
    bool listing;

    /// <summary>The mode the session must be in, none for the program's own.</summary>
    public string? Mode { get; init; }
    /// <summary>The one model the program runs, where it offers no choice of any.</summary>
    public string? Fixed { get; init; }
    /// <summary>What the session is given of the setup its person and project already have.</summary>
    public AcpSetup Setup { get; init; } = AcpSetup.Nothing;

    protected override void Initialize()
    {
        // A door call outside this run's open turn has no turn to report in: refuse it rather than leave the program waiting.
        doors = new(start, dialect.Provider, Close);
        var servers = doors.Start(Stopping, proposal => Call(Stopping, () =>
        {
            if (acp.Running(proposal.Act)) Apply(acp.Door(proposal));
            else doors.Result(proposal.Act, ActEnd.Refused, "no turn of this run is open");
        }), () => system.Site is null ? new PipeLine() : new SiteLine(Machine, system, start.Folder, answered.Task));
        OpeningCheck = doors.Completion;
        acp = new(start, dialect, Tree, servers) { Mode = Mode, Fixed = Fixed, Setup = Setup };
        Apply(acp.Open());
    }

    protected override void Turn(int turn, Entry input)
    {
        doors.Turn(turn);
        Apply(acp.Turn(turn, input));
    }

    protected override void SetEffort(string? effort)
    {
        var (to, refused) = acp.EffortFor(effort);
        if (refused is not null) EffortRefused(refused);
        // A session without levels has none to go back from.
        else if (to is null) EffortSettled(!acp.HasEfforts);
        else MoveEffort(acp.Effort, to, level => level == to, kept => effort is null ? null : $"{dialect.Provider} did not take the effort {to} and kept {kept}");
    }

    protected override void PutEffort(string? level) => Apply(acp.PutEffort(level));

    // ACP takes no message into a running prompt.
    protected override void Say(int turn, Entry message) => Publish(new Report.SayNotTaken(message.N));
    protected override void Interrupt(int? turn)
    {
        Apply(acp.Interrupt(turn));
        doors.End(turn);
    }
    protected override void Decide(ActId act, bool allow, string? reason) => Apply(acp.Decide(act, allow));
    protected override void Result(ActId act, ActEnd end, string text) => doors.Result(act, end, text);

    protected override void Read(string? line, string loss)
    {
        if (line == null)
        {
            Lost(loss);
            return;
        }
        answered.TrySetResult();
        Apply(acp.Read(line));
        if (!joining) Join();
        if (listing || !acp.AwaitsTools) return;
        listing = true;
        OpeningCheck = Task.WhenAll(doors.Completion, ListAsync(Stopping));
    }

    bool joining;

    void Join()
    {
        joining = acp.Joining && AskAgain(Join);
        if (!joining && acp.Joining) Apply(acp.Join());
    }

    // The protocol has a program connect its servers before it answers session/new, and then the tools were asked for by now.
    async Task ListAsync(CancellationToken stop)
    {
        await doors.Listed.WaitAsync(Listing, Clock, stop).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        await Call(stop, () => Apply(acp.Serve())).ConfigureAwait(false);
    }

    void Apply(Step step)
    {
        foreach (var line in step.Send) Send(line);
        foreach (var report in step.Publish)
        {
            if (report is Report.TurnEnded end) doors.End(end.Turn);
            Publish(report);
        }
        if (step.Lost is not { } why)
        {
            if (step.Effort is { } answer) EffortAnswered(answer);
            return;
        }
        if (step.Unsuited) Unsuited(why);
        else Lost(why);
    }
}
