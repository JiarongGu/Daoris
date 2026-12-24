using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Driver;
using Daoris.Extension;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Example.Scribe;

/// <summary>Another maker's agent as a provider beside the others. Its program speaks a protocol of its own (README.md), which these classes put into
/// Daoris's words and back. They decide nothing: what a role allows and what becomes of a result is Daoris's to say.</summary>
public sealed class Scribe : IExtension<IReadOnlyList<IDriver>>
{
    public IReadOnlyList<IDriver> Extend(IReadOnlyList<IDriver> current, Start start) => current.With(new ScribeDriver(start.Clock));
}

sealed class ScribeDriver(TimeProvider clock) : IDriver
{
    internal const string Name = "scribe", Model = "scribe-1";

    // The stand-in travels with the driver and runs on Node. A real maker's program is on the person's PATH, and its name alone goes here.
    static readonly string Program = Path.Combine(Path.GetDirectoryName(typeof(ScribeDriver).Assembly.Location)!, "agent", "scribe.mjs");

    readonly Card card = new(Name)
    {
        Models = [new(Model, 32_000)], Family = "Example", LaunchVariables = ["PATH"], DeliversRefusalReason = true,
        // What was said before this maker took over reaches it as one text.
        Seeding = Seeding.Plain,
        // The promise a role relies on: it asks before each file it reads or writes and can do nothing else of its own.
        Own = OwnRules.Classes.ToImmutableDictionary(of => of, of => of is ActClass.Read or ActClass.Write ? Hold.Waits : Hold.Absent),
        ReadOnly = [ActClass.Read],
    };

    public Card Describe() => card;

    /// <summary>StreamRun starts the program, waits for its Ready and ends it, whatever happens in between.</summary>
    public Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct) => StreamRun.StartAsync(machine, clock, (system, _) =>
        Task.FromResult(new StreamRun.Prepared("node", [system.Folder(Program)], start.Folder, system.Start(start.Env),
            program => new ScribeRun(start, sink, machine, program, clock))), ct);
}

/// <summary>One conversation with the program. StreamRun calls these one at a time, so none of it needs a lock.</summary>
sealed class ScribeRun(RunStart start, IRunSink sink, IMachine machine, ProgramStarted program, TimeProvider clock)
    : StreamRun(sink, machine, program, clock, warm: false)
{
    string? before = start.Plain;
    // The turn the program is in, 0 between two.
    int open;

    void Tell(object line) => Send(JsonSerializer.Serialize(line));

    protected override void Initialize()
    {
        string[] may = [.. new[] { ActClass.Read, ActClass.Write }.Where(of => start.Own[of] != Cell.Refused && !(start.ReadOnly && of == ActClass.Write))
            .Select(of => of == ActClass.Read ? "read" : "write")];
        Tell(new
        {
            open = new
            {
                model = start.Cast.Model ?? ScribeDriver.Model, may,
                tools = start.Doors.Select(door => new { name = door.Key, description = door.Value.Description, input = door.Value.InputSchema }),
            },
        });
    }

    protected override void Turn(int turn, Entry input)
    {
        open = turn;
        Tell(new { say = input.Text, before });
        before = null;
    }

    protected override void Interrupt(int? turn)
    {
        if (open != 0 && (turn ?? open) == open) Tell(new { stop = true });
    }

    // It takes no words while it works. Daoris gives them with the next turn.
    protected override void Say(int turn, Entry message) => Publish(new Report.SayNotTaken(message.N));

    protected override void Decide(ActId act, bool allow, string? reason) => Answer(act, allow, reason);
    protected override void Result(ActId act, ActEnd end, string text) => Answer(act, end == ActEnd.Done, text);

    // A word on something from a turn that is over has nobody waiting for it.
    void Answer(ActId act, bool ok, string? text)
    {
        if (act.Turn == open) Tell(new { answer = act.Id, ok, text });
    }

    protected override void Read(string? line, string loss)
    {
        if (line is null)
        {
            Lost(loss);
            return;
        }
        try { Heard(JsonElement.Parse(line)); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException) { Publish(new Report.Malformed(line)); }
    }

    void Heard(JsonElement said)
    {
        if (said.Flag("ready")) Publish(new Report.Ready(Mark: null, Tree));
        else if (open == 0) throw new JsonException("no turn is open");
        else if (said.Optional("model") is { } model) Publish(new Report.Ran(open, ScribeDriver.Name, start.Cast.Account, model, Effort: null));
        else if (said.Optional("ask") is { } ask) Asked(new(start.Run, open, ask), said);
        else if (said.Optional("did") is { } did) Publish(new Report.ActDone(new(start.Run, open, did), said.Text("text")) { Failed = said.Flag("failed") });
        else if (said.Optional("end") is { } end) Ended(end, said);
        else Publish(new Report.Text(open, said.Text("text")));
    }

    void Asked(ActId act, JsonElement said)
    {
        if (said.Optional("tool") is { } tool)
        {
            if (!start.Doors.TryGetValue(tool, out var door)) Answer(act, false, $"There is no tool {tool}.");
            else
                try { Publish(door.Propose(act, tool, said.Field("with"))); }
                catch (JsonException e) { Answer(act, false, e.Message); }
            return;
        }
        var does = said.Name("does");
        if (does is not ("read" or "write"))
        {
            Answer(act, false, $"It cannot {does} here.");
            return;
        }
        var (of, deed) = does == "read" ? (ActClass.Read, Deed.Read) : (ActClass.Write, Deed.Write);
        var path = said.Name("path");
        Publish(new Report.ActProposed(act, of, Door: null, said.GetRawText()) { NeedsDecision = true, About = new(deed, path), Files = [new(path)] });
    }

    void Ended(string how, JsonElement said)
    {
        var turn = open;
        open = 0;
        Publish(how switch
        {
            "done" => new Report.TurnEnded(turn, "yielded"),
            "stopped" => new Report.TurnEnded(turn, "interrupted"),
            _ => Report.TurnEnded.ProviderFailure(turn, said.Optional("why") ?? how),
        });
    }
}
