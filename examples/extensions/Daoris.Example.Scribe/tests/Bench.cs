using System.Collections.Immutable;
using System.Text.Json;
using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Extension;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Hal.Windows;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;
using Xunit.Abstractions;
using Entry = Daoris.Runtime.Entry;

namespace Daoris.Example.Scribe.Tests;

/// <summary>Daoris's side of one conversation: it opens the driver, starts the program it asks for and keeps the order of what it reports. The program
/// is a real one in a folder of its own. Of this machine it is given the search path alone, so it finds no home or account of the person's.</summary>
sealed class Bench(ITestOutputHelper output) : IMachine, IRunSink, IAsyncDisposable
{
    readonly WindowsPlatform platform = new();
    readonly Channel<Report> reports = Channel.CreateUnbounded<Report>();
    readonly CancellationTokenSource patience = new(TimeSpan.FromSeconds(30));
    ITree? tree;
    ProgramGrace grace;
    IRun? run;
    int turn;

    public string Folder { get; } = Directory.CreateTempSubdirectory("scribe-").FullName;
    /// <summary>How the program ended, once it has.</summary>
    public Task<Exit> Ended => tree!.Exited.WaitAsync(patience.Token);

    /// <summary>A role that asks about reading and writing, has one tool of Daoris's and names the search path.</summary>
    public RunStart Role => new("session", 1, new("scribe", "scribe-1"), OwnRules.None.With(Cell.Ask, ActClass.Read, ActClass.Write),
        ImmutableSortedDictionary<string, RunDoor>.Empty.Add(RuntimeProtocol.HandBackDoor, HandBack()), [], Plain: "", Mark: null, Folder,
        ImmutableSortedDictionary<string, string>.Empty.Add("PATH", Environment.GetEnvironmentVariable("PATH")!));

    public static RunDoor HandBack(Action<JsonElement>? check = null) => new(RuntimeProtocol.HandBack, "Hand back the result.", JsonElement.Parse("""
        {"type":"object","required":["result"],"properties":{"result":{"type":"string"},"files":{"type":"array","items":{"type":"string"}}}}
        """), check ?? (_ => { }), field: "result");

    public async Task OpenAsync(RunStart start)
    {
        var driver = Assert.Single(new Scribe().Extend([], new Start("home", TimeProvider.System)));
        run = await driver.Open(start, this, this, patience.Token);
        await Next<Report.Ready>();
    }

    public async Task Say(string words)
    {
        output.WriteLine($"> {words}");
        await run!.Turn(++turn, new Entry(turn, turn == 1 ? Entry.Brief : Entry.Message, words, From: RuntimeProtocol.Person), patience.Token);
        Assert.Equal((turn, "scribe-1"), await Next<Report.Ran>() is var ran ? (ran.Turn, ran.Model) : default);
    }

    /// <summary>The next report, which must be of this kind.</summary>
    public async Task<T> Next<T>() where T : Report
    {
        var report = await reports.Reader.ReadAsync(patience.Token);
        output.WriteLine($"< {report}");
        return Assert.IsType<T>(report);
    }

    /// <summary>The next thing it wants to do of its own, which waits for the word given here.</summary>
    public async Task Wants(ActClass of, string path, string? refusal = null)
    {
        var act = await Next<Report.ActProposed>();
        Assert.Equal((of, path, true), (act.Class, act.About?.Subject, act.NeedsDecision));
        await run!.Decide(act.Act, refusal is null, refusal, patience.Token);
        if (refusal is null) Assert.Equal((act.Act, false), await Next<Report.ActDone>() is var done ? (done.Act, done.Failed) : default);
    }

    /// <summary>The result it hands back, which is taken.</summary>
    public async Task<Report.ActProposed> HandsBack()
    {
        var act = await Next<Report.ActProposed>();
        Assert.Equal((ActClass.Door, RuntimeProtocol.HandBackDoor), (act.Class, act.Door));
        await run!.Result(act.Act, ActEnd.Done, "kept", patience.Token);
        return act;
    }

    public async Task<string> Says() => (await Next<Report.Text>()).Said;
    public async Task EndsTurn(string how) => Assert.Equal((turn, how), await Next<Report.TurnEnded>() is var end ? (end.Turn, end.Reason) : default);
    public Task Interrupt() => run!.Interrupt(turn, patience.Token);
    public void Kill() => tree!.Kill();

    /// <summary>Close it as Daoris does and read its last report. Nothing may follow it.</summary>
    public async Task<Report.RunEnded> CloseAsync()
    {
        await run!.DisposeAsync().AsTask().WaitAsync(patience.Token);
        var end = await Next<Report.RunEnded>();
        Assert.False(reports.Reader.TryRead(out _));
        return end;
    }

    public async ValueTask DisposeAsync()
    {
        if (run is not null) await run.DisposeAsync();
        if (tree is not null) await tree.DisposeAsync();
        patience.Dispose();
        Directory.Delete(Folder, recursive: true);
    }

    void IRunSink.Report(Report report) => reports.Writer.TryWrite(report);

    // Daoris adds nothing to what the system itself needs. The search path is the role's or its account's to give, as the card says.
    public Task<CallResult<ProgramEnvironment>> EnvironmentAsync(CancellationToken ct) => Task.FromResult(new CallResult<ProgramEnvironment>(null,
        Value: new(platform.Processes.RequiredEnvironment, platform.Processes.VariableNames)));

    public Task<CallResult<ProgramStarted>> StartAsync(string program, IReadOnlyList<string> args, string folder, IReadOnlyDictionary<string, string> env,
        ProgramGrace grace, CancellationToken ct)
    {
        if (platform.Processes.Start(new(program, args, env, platform.Paths.FromSystem(folder))) is not StartResult.Started { Tree: var started })
            throw new InvalidOperationException($"{program} did not start. Is it installed and on the PATH?");
        (tree, this.grace) = (started, grace);
        return Task.FromResult(new CallResult<ProgramStarted>(null, Value: new("tree", tree.Id) { Streams = new(tree.Input, tree.Output, tree.Error, () => { }) }));
    }

    public async Task<int> EndedAsync(string name, CancellationToken ct) => (await tree!.Exited.WaitAsync(ct)).Code;

    // The end Daoris gives every program: its input ends, it has its grace, and what still runs is killed.
    public async Task EndAsync(string name, CancellationToken ct)
    {
        await new Grace(grace.AfterInput, grace.AfterAsk).GiveAsync(tree!, TimeProvider.System);
        tree!.Kill();
        await tree.Exited.WaitAsync(ct);
    }

    // This driver reads no files of the person's. One that does is given these too.
    Task<CallResult<FileEntry>> IMachine.StatAsync(string path, CancellationToken ct) => throw new NotSupportedException();
    Task<IReadOnlyList<byte[]>> IMachine.ReadFilesAsync(string folder, string suffix, CancellationToken ct) => throw new NotSupportedException();
    Task<IReadOnlyList<(string Name, bool Folder)>> IMachine.ListAsync(string folder, CancellationToken ct) => throw new NotSupportedException();
    Task<byte[]?> IMachine.ReadFileAsync(string path, CancellationToken ct) => throw new NotSupportedException();
}
