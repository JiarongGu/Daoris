using System.Collections.Immutable;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Extension;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;

namespace Daoris.Driver.Tests;

/// <summary>One more maker, with a line protocol of its own, written on the kit alone: it takes a brief about ordinary files, works through its program and hands
/// the result back with the files it made.</summary>
public sealed class OwnProtocolTests : IRunSink, IAsyncDisposable
{
    readonly CancellationToken ct = Patience.Token;
    readonly Channel<Report> reports = Channel.CreateUnbounded<Report>();
    readonly MemoryFiles files = new();
    readonly FakeProcesses processes;
    readonly Captures.Machine machine;
    readonly IDriver driver;

    public OwnProtocolTests()
    {
        files.CreateFolder(Daoris.Hal.FilePath.Parse("/trip"));
        processes = new(files);
        machine = new(files, processes, new MemoryPaths(), processes.Clock);
        driver = Assert.Single(((IExtension<IReadOnlyList<IDriver>>)new Maker()).Extend([], new Start("/home", processes.Clock)));
    }

    void IRunSink.Report(Report report) => reports.Writer.TryWrite(report);
    async Task<T> Next<T>() where T : Report => Assert.IsType<T>(await reports.Reader.ReadAsync(ct));
    public ValueTask DisposeAsync() => machine.DisposeAsync();

    static readonly RunDoor HandBack = new(RuntimeProtocol.HandBack, "Hand back the result.",
        JsonElement.Parse("""{"type":"object","properties":{"result":{"type":"string"},"files":{"type":"array"}},"required":["result"]}"""),
        given => { if (!given.TryGetProperty("result", out _)) throw new JsonException("result is required"); }, "result");

    Task<IRun> Open() => driver.Open(new RunStart("s1", 4, new Cast("fourth", "fourth-1", Account: "home"), OwnRules.None,
        ImmutableSortedDictionary<string, RunDoor>.Empty.Add(RuntimeProtocol.HandBackDoor, HandBack), [], "", null, "/trip",
        ImmutableSortedDictionary<string, string>.Empty), this, machine, ct);

    void Program(Func<string, string[]> answer, string[]? first = null) => processes.Register("fourth", async (io, _) =>
    {
        using var reader = new StreamReader(io.Input);
        await using var writer = new StreamWriter(io.Output) { NewLine = "\n", AutoFlush = true };
        foreach (var line in first ?? []) await writer.WriteLineAsync(line);
        while (await reader.ReadLineAsync() is { } line)
            foreach (var said in answer(line)) await writer.WriteLineAsync(said);
        return 0;
    });

    [Fact]
    public async Task A_brief_about_ordinary_files_comes_back_with_the_files_it_made()
    {
        Program(line => JsonElement.Parse(line) switch
        {
            var heard when heard.Has("say") => ["""{"model":"fourth-1"}""",
                """{"door":"hand_back","with":{"result":"行程排好了","files":["行程.docx","预算.xlsx","行程.docx"]}}"""],
            var heard when heard.Optional("result") is { } answer => [JsonSerializer.Serialize(new { words = answer }), """{"end":true}"""],
            _ => [],
        }, ["""{"ready":true}"""]);
        await using (var run = await Open())
        {
            await Next<Report.Ready>();
            await run.Turn(1, new Entry(1, Entry.Brief, "把行程和预算整理成两个文件"), ct);
            Assert.Equal(("fourth-1", "home"), await Next<Report.Ran>() is var ran ? (ran.Model, ran.Account) : default);
            var act = await Next<Report.ActProposed>();
            Assert.Equal((ActClass.Door, RuntimeProtocol.HandBackDoor, "行程排好了", new ActId(4, 1, "1")), (act.Class, act.Door, act.Input, act.Act));
            Assert.Equal(["行程.docx", "预算.xlsx"], act.Files!.Select(file => file.Path));
            await run.Result(act.Act, ActEnd.Done, "收到", ct);
            Assert.Equal("收到", (await Next<Report.Text>()).Said);
            Assert.Equal("yielded", (await Next<Report.TurnEnded>()).Reason);
            // Nothing in this protocol asks for another effort, and the kit says so for it.
            Assert.False(await ((IEffortRun)run).SetEffort("high", ct));
        }
        Assert.Equal(("closed", 0), await Next<Report.RunEnded>() is var end ? (end.Reason, end.Exit) : default);
    }

    [Fact]
    public async Task A_program_that_leaves_before_it_is_ready_ends_the_run_with_its_last_words()
    {
        processes.Register("fourth", async (io, killed) =>
        {
            await io.Error.WriteAsync("sign in first\n"u8.ToArray(), killed);
            return 3;
        });
        await Open();
        var end = await Next<Report.RunEnded>();
        Assert.Equal((3, "sign in first"), (end.Exit, Assert.Single(end.LastLines!.Value)));
    }

    /// <summary>{"say":…} and {"result":…} in; {"ready":true}, {"model":…}, {"words":…}, {"door":…,"with":…} and {"end":true} out.</summary>
    sealed class Maker : IExtension<IReadOnlyList<IDriver>>
    {
        public IReadOnlyList<IDriver> Extend(IReadOnlyList<IDriver> current, Start start) => current.With(new Fourth(start.Clock));
    }

    sealed class Fourth(TimeProvider clock) : IDriver
    {
        public Card Describe() => new("fourth") { Models = [new("fourth-1", 100_000)], Family = "Fourth", Seeding = Seeding.Plain };

        public Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct) => StreamRun.StartAsync(machine, clock,
            (system, _) => Task.FromResult(new StreamRun.Prepared("fourth", [], system.Folder(start.Folder), system.Start(start.Env),
                program => new Run(start, sink, machine, program, clock))), ct);
    }

    sealed class Run(RunStart start, IRunSink sink, IMachine machine, ProgramStarted program, TimeProvider clock) : StreamRun(sink, machine, program, clock, false)
    {
        int turn, acts;
        protected override void Initialize() { }
        protected override void Turn(int number, Entry input) { turn = number; Send(JsonSerializer.Serialize(new { say = input.Text })); }
        protected override void Read(string? line, string loss)
        {
            if (line is null) { Lost(loss); return; }
            var said = JsonElement.Parse(line);
            if (said.Has("ready")) Publish(new Report.Ready(null, Tree));
            if (said.Optional("model") is { } model) Publish(new Report.Ran(turn, "fourth", start.Cast.Account, model, null));
            if (said.Optional("words") is { } words) Publish(new Report.Text(turn, words));
            if (said.Optional("door") is { } door) Publish(start.Doors[door].Propose(new(start.Run, turn, $"{++acts}"), door, said.GetProperty("with")));
            if (said.Flag("end")) Publish(new Report.TurnEnded(turn, "yielded"));
        }
        protected override void Result(ActId act, ActEnd end, string text) => Send(JsonSerializer.Serialize(new { result = text }));
        protected override void Interrupt(int? number) { }
        protected override void Say(int number, Entry message) => Publish(new Report.SayNotTaken(message.N));
        protected override void Decide(ActId act, bool allow, string? reason) { }
    }
}
