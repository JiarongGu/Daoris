using System.Text.Json.Nodes;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;
using static Daoris.Driver.Claude.Tests.Recordings;
using static Daoris.Runtime.RuntimeService;

namespace Daoris.Driver.Claude.Tests;

public sealed class SessionTests
{
    static readonly Policy Policy = new(1, Rig.Ending);
    static readonly Line[] Handshake = [Initialize, .. McpInitialize, Ready];

    static async Task<Rig> Open()
    {
        var settings = JsonNode.Parse(Rig.Machine())!;
        settings["defaults"]!["cast"]!["provider"] = "claude";
        settings["defaults"]!["env"] = new JsonObject { ["PATH"] = "/tools" };
        var clock = new FakeClock();
        var rig = await Rig.Open(new Rig.Recorded(), settings.ToJsonString(), Policy,
            [new Scripted(Rig.Provider), RunTests.CreateDriver(clock)], clock: clock).WaitAsync(Patience.Token);
        await rig.Files.CreateFolderAsync(FilePath.Parse("/work/w"));
        return rig;
    }

    static async Task<string> ThroughExit(Rig rig)
    {
        var first = new Replay(Tape([.. Handshake, User(@"[instructions]\n\n\ngo"), .. Initialized, List, Doors,
            Init("\"mcp__daoris__hand_back\""), Ran, Error("diagnostic"), Exit(17)]));
        rig.Processes.Register("claude", first.Play);
        var (id, _) = await rig.Start("go");
        await rig.Until(m => m.Message.Kind is RunClosed or Closed);
        first.Verify();
        return id;
    }

    static async Task<string> ThroughRetry(Rig rig)
    {
        var id = await ThroughExit(rig);
        var retry = new Replay(Tape([.. Handshake, User(@"[instructions]\n\n\n[brief]\ngo\n\ncontinue"), Ran, Yield]));
        rig.Processes.Register("claude", retry.Play);
        await rig.Advance(Policy.Backoff);
        var ready = await rig.Until(m => Rig.Became(id, SessionState.WaitingOnPerson)(m) || m.Message.Kind == Closed);
        retry.Verify();
        Assert.Equal(Became, ready[^1].Message.Kind);
        return id;
    }

    [Fact]
    public async Task A_configured_session_keeps_the_program_exit_and_diagnostic()
    {
        await using var rig = await Open();
        var id = await ThroughExit(rig);

        var record = rig.Record();
        var start = record.Single(m => m.Message.Kind == HalProtocol.Start);
        Assert.Equal(Rig.Body(record.Single(Rig.Written(Opened, id)))["consumer"]!.GetValue<long>(), start.From);
        Assert.Contains("PATH=/tools", Assert.IsType<Value.Texts>(start.Message.Attrs[HalProtocol.AttrNames.Env]).V);
        var exit = record.Single(m => m.Message.Kind == HalProtocol.ProcEnded && m.Message.Re == start.Seq);
        Assert.Equal(exit.Message.Subject, Rig.Body(record.Single(Rig.Written(RunOpened, id)))["tree"]!.GetValue<string>());
        Assert.Equal(Value.Of(17), exit.Message.Attrs[HalProtocol.AttrNames.Code]);
        var closed = Rig.Body(record.Single(Rig.Written(RunClosed, id)));
        Assert.Equal(17, closed["exit"]!.GetValue<int>());
        Assert.Contains("diagnostic", closed["lastLines"]!.AsArray().Select(l => l!.GetValue<string>()));
    }

    [Fact]
    public async Task A_retry_opens_a_new_tree_and_records_the_model_that_ran()
    {
        await using var rig = await Open();
        var id = await ThroughRetry(rig);

        var record = rig.Record();
        Assert.Equal("actual", Rig.Body(record.Last(Rig.Written(TurnEnded, id)))["ran"]!["model"]!.GetValue<string>());
        var tree = Rig.Body(record.Last(Rig.Written(RunOpened, id)))["tree"]!.GetValue<string>();
        Assert.NotEqual(record.Single(m => m.Message.Kind == HalProtocol.ProcEnded).Message.Subject, tree);
        var replacement = record.Last(m => m.Message.Kind == HalProtocol.Start);
        var started = record.Single(m => m.Message.Kind == HalProtocol.Done && m.Message.Re == replacement.Seq);
        Assert.Equal(Rig.Body(started)["tree"]!.GetValue<string>(), tree);
    }

    [Fact]
    public async Task Hal_ends_the_resident_tree_and_recovery_records_lost_without_a_kill()
    {
        await using var rig = await Open();
        var id = await ThroughRetry(rig);
        var resident = Rig.Body(rig.Record().Last(Rig.Written(RunOpened, id)));
        Assert.Equal(1, rig.Processes.Alive);

        await using var again = await rig.Restart(new Scripted(Rig.Provider));

        Assert.Equal(0, rig.Processes.Alive);
        var record = again.Record();
        var closed = Rig.Body(record.Last(Rig.Written(RunClosed, id)));
        Assert.Equal(resident["run"]!.GetValue<int>(), closed["run"]!.GetValue<int>());
        Assert.Equal("lost", closed["reason"]!.GetValue<string>());
        Assert.DoesNotContain(record, m => m.Message.Kind == HalProtocol.KillTree);
    }

    [Fact]
    public async Task A_second_restart_leaves_the_lost_run_alone()
    {
        await using var rig = await Open();
        var id = await ThroughRetry(rig);
        await using var again = await rig.Restart(new Scripted(Rig.Provider));

        await using var twice = await again.Restart(new Scripted(Rig.Provider));
        var record = twice.Record();
        Assert.Single(record.Where(Rig.Written(RunClosed, id)), m => Rig.Body(m)["reason"]!.GetValue<string>() == "lost");
        Assert.DoesNotContain(record, m => m.Message.Kind == HalProtocol.KillTree);
    }
}
