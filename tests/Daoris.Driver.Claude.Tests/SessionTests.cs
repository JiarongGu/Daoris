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
    [Fact]
    public async Task A_configured_session_keeps_the_program_exit_and_recovery_ends_only_the_resident_tree_before_lost()
    {
        var settings = JsonNode.Parse(Rig.Machine())!;
        settings["defaults"]!["cast"]!["provider"] = "claude";
        settings["defaults"]!["env"] = new JsonObject { ["PATH"] = "/tools" };
        var clock = new FakeClock();
        var policy = new Policy(1, Rig.Ending);
        var scripted = new Scripted(Rig.Provider);
        await using var rig = await Rig.Open(new Rig.Recorded(), settings.ToJsonString(), policy,
            [scripted, RunTests.CreateDriver(clock)], clock: clock).WaitAsync(Patience.Token);
        await rig.Files.CreateFolderAsync(FilePath.Parse("/work/w"));
        Line[] open = [Initialize, .. McpInitialize, Ready];
        var first = new Replay(Tape([.. open, User(@"[instructions]\n\n\ngo"), .. Initialized, List, Doors,
            Init("\"mcp__daoris__hand_back\""), Ran, Error("diagnostic"), Exit(17)]));
        rig.Processes.Register("claude", first.Play);
        var (id, _) = await rig.Start("go");
        var read = await rig.Until(m => m.Message.Kind is RunClosed or Closed);
        first.Verify();
        var start = rig.Record().Single(m => m.Message.Kind == HalProtocol.Start);
        Assert.Equal(Rig.Body(read.Single(Rig.Written(Opened, id)))["consumer"]!.GetValue<long>(), start.From);
        Assert.Contains("PATH=/tools", Assert.IsType<Value.Texts>(start.Message.Attrs[HalProtocol.AttrNames.Env]).V);
        var exit = rig.Record().Single(m => m.Message.Kind == HalProtocol.ProcEnded && m.Message.Re == start.Seq);
        Assert.Equal(exit.Message.Subject, Rig.Body(read.Single(Rig.Written(RunOpened, id)))["tree"]!.GetValue<string>());
        Assert.Equal(Value.Of(17), exit.Message.Attrs[HalProtocol.AttrNames.Code]);
        Assert.Equal(17, Rig.Body(read[^1])["exit"]!.GetValue<int>());
        Assert.Contains("diagnostic", Rig.Body(read[^1])["lastLines"]!.AsArray().Select(l => l!.GetValue<string>()));

        var retry = new Replay(Tape([.. open, User(@"[instructions]\n\n\n[brief]\ngo\n\ncontinue"), Ran, Yield]));
        rig.Processes.Register("claude", retry.Play);
        await rig.Advance(policy.Backoff);
        var ready = await rig.Until(m => Rig.Became(id, SessionState.WaitingOnPerson)(m) || m.Message.Kind == Closed);
        retry.Verify();
        Assert.Equal("actual", Rig.Body(ready.Last(Rig.Written(TurnEnded, id)))["ran"]!["model"]!.GetValue<string>());
        var tree = Rig.Body(ready.Last(Rig.Written(RunOpened, id)))["tree"]!.GetValue<string>();
        Assert.NotEqual(exit.Message.Subject, tree);

        await using var again = await rig.Restart(scripted);
        var record = again.Record();
        var lost = record.Last(Rig.Written(RunClosed, id));
        Assert.Equal("lost", Rig.Body(lost)["reason"]!.GetValue<string>());
        var kill = Assert.Single(record, m => m.Message.Kind == HalProtocol.KillTree);
        Assert.Equal(again.Runtime, kill.From);
        Assert.Equal(Value.Of(tree), kill.Message.Attrs[HalProtocol.AttrNames.Tree]);
        var replacement = record.Last(m => m.Message.Kind == HalProtocol.Start);
        var started = record.Single(m => m.Message.Kind == HalProtocol.Done && m.Message.Re == replacement.Seq);
        Assert.Equal(Rig.Body(started)["tree"]!.GetValue<string>(), tree);
        var reply = record.Single(m => m.Message.Re == kill.Seq && m.Message.Kind == HalProtocol.Fault);
        Assert.Equal(Value.Of(nameof(Fault.NotFound)), reply.Message.Attrs[HalProtocol.AttrNames.Fault]);
        Assert.True(reply.Seq < lost.Seq);

        await using var twice = await again.Restart(scripted);
        Assert.Single(twice.Record(), m => m.Message.Kind == HalProtocol.KillTree);
    }
}
