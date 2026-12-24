using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Runtime.Protocol;
using Xunit;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Runtime.Tests;

/// <summary>A run is given the setup its role chose, and says what became of it (note 117).</summary>
public sealed class SetupTests
{
    static readonly Setup Own = new([], [SetupPart.Instructions]);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_reader_is_given_the_setup_of_a_reader_and_a_summary_none(bool reader)
    {
        var session = Rig.Fold(Session.Fold(null, new Requested("s", "builder", new("w"), "work", "build", new("p")) { ReadOnly = reader }),
            new Opened("s", 1, "builder", new("w"), new("p"), 7), new Entered("s", new(1, Entry.Instructions, "")), new Entered("s", new(2, Entry.Brief, "build")));
        var given = Given.BuiltIn with { Cast = new("p", "asked"), ReaderSetup = Own };
        RunStart Decided(Do.Open? request = null) => Assert.IsType<RunPlan.Seed>(RunPlan.Decide(session, new Scripted("p").Describe(), given, 0, request)).Start;
        Assert.Equal(reader ? Own : Setup.Usual, Decided().Setup);
        Assert.Equal(Setup.None, Decided(new Do.Open(Summary: new(1, 1, 1, null), Source: [new(1, 2)])).Setup);
    }

    sealed class Bringing(Scripted driver, params Brought[] brought) : IDriver
    {
        public Card Describe() => driver.Describe();
        public Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct) => driver.Open(start, new Telling(sink, brought), machine, ct);
        sealed class Telling(IRunSink sink, Brought[] brought) : IRunSink
        {
            public void Report(Report report) => sink.Report(report is Report.Ready ready ? ready with { Brought = brought } : report);
        }
    }

    [Fact]
    public async Task What_a_driver_brought_is_in_the_record_of_the_run_it_opened()
    {
        Brought[] brought = [new(SetupPart.Instructions, SetupFrom.Project, "AGENTS.md", "/work/w/AGENTS.md"),
            new(SetupPart.Mcp, SetupFrom.Personal, "notes", null, BroughtState.Failed, "no such program")];
        await using var rig = await Rig.Open(new Rig.Recorded(), Rig.Machine(), new Policy(Rig.Ending, Retries: 0), [new Bringing(new Scripted(Rig.Provider), brought)]);
        var (id, _) = await rig.Start("go");
        var opened = Rig.Body((await rig.Until(Rig.Written(RuntimeProtocol.RunOpened, id)))[^1]);
        Assert.Equal("""[{"part":"instructions","from":"project","name":"AGENTS.md","path":"AGENTS.md"},{"part":"mcp","from":"personal","name":"notes","state":"failed","detail":"no such program"}]""",
            opened["brought"]!.ToJsonString());
    }
}
