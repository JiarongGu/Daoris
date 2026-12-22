using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Driver.Grok;

sealed class GrokRun(RunStart start, IRunSink sink, IMachine machine, ProgramStarted program, TimeProvider clock)
    : StreamRun(sink, machine, program, clock, false)
{
    GrokDoors doors = null!;
    Acp acp = null!;

    protected override void Initialize()
    {
        // A door call outside this run's open turn has no turn to report in: refuse it rather than leave Grok waiting.
        doors = new(start, Close);
        var servers = doors.Start(Stopping, (act, name, input) => Call(Stopping, () =>
        {
            if (acp.Running(act)) Apply(acp.Door(act, name, input));
            else doors.Result(act, ActEnd.Refused, "no turn of this run is open");
        }));
        OpeningCheck = doors.Completion;
        acp = new(start, Tree, servers);
        Apply(acp.Open());
    }

    protected override void Turn(int turn, Entry input)
    {
        doors.Turn(turn);
        Apply(acp.Turn(turn, input));
    }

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
        if (line == null) Lost(loss);
        else Apply(acp.Read(line));
    }

    void Apply(Step step)
    {
        foreach (var line in step.Send) Send(line);
        foreach (var report in step.Publish)
        {
            if (report is Report.TurnEnded end) doors.End(end.Turn);
            Publish(report);
        }
        if (step.Lost is { } why) Lost(why);
    }
}
