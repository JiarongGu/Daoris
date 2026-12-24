using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Driver.Claude;
using Daoris.Driver.Claude.Tests;
using Daoris.Driver.Codex;
using Daoris.Hal;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;
using static Daoris.Driver.Claude.Tests.Recordings;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Driver.Cross.Tests;

/// <summary>One role's rules on the acts of whichever maker plays it: the real drivers over taped programs, the gate and configuration between them.</summary>
public sealed class RoleTests
{
    static async Task<Rig> Open(params (ActClass Class, string Cell)[] rules)
    {
        var settings = JsonNode.Parse(Rig.Machine(doors: rules))!;
        settings["defaults"]!["cast"] = JsonNode.Parse("""
            {"provider":"claude","model":"first","next":[{"provider":"codex","model":"middle"}]}
            """);
        settings["defaults"]!["env"] = new JsonObject { ["PATH"] = "/tools" };
        settings["accounts"] = JsonNode.Parse("""
            {"claude":[{"name":"day","env":{"CLAUDE_CONFIG_DIR":"/homes/day"}}],
             "codex":[{"name":"second","env":{"CODEX_HOME":"/cast"}}]}
            """);
        var clock = new FakeClock();
        var rig = await Rig.Open(new Rig.Recorded(), settings.ToJsonString(), new Policy(Rig.Ending),
            [new Scripted(Rig.Provider), new ClaudeDriver("/account", [new("first", 200_000)], clock), new CodexDriver([new("middle", 200_000)], clock)],
            clock: clock).WaitAsync(Patience.Token);
        await rig.Files.CreateFolderAsync(FilePath.Parse("/work/w"));
        return rig;
    }

    // A program that leaves its script ends its run: stop waiting there, so its own check says what went wrong.
    static async Task Settled(Rig rig, string id, int run)
    {
        var opened = (await rig.Until(m => Rig.Written(Closed, id)(m) || Rig.Written(RunOpened, id)(m) && Rig.Body(m)["run"]!.GetValue<int>() == run))[^1];
        await rig.Until(m => Rig.Became(id, SessionState.WaitingOnPerson)(m) || m.Message.Subject == id && m.Message.Kind is Closed or RunClosed,
            opened.Seq - 1);
    }

    static string Behaviour(Replay claude) => Assert.Single(claude.Answers).Field("response").Field("response").Name("behavior");

    [Fact]
    public async Task A_role_that_refuses_writes_refuses_them_on_the_next_maker_too()
    {
        await using var rig = await Open((ActClass.Write, "false"));
        var claude = new Replay(Tape([.. Handshake, User(@"[instructions]\n\n\ngo"), Ran, Ask("q", "a", "Write", """{"file_path":"one"}"""),
            Anything, Yield]));
        string? decision = null;
        var codex = new CodexServer(Patience.Token) { Turns = async s =>
        {
            await s.BeginTurn(text: null);
            decision = await s.Patch();
            await s.Finish();
        } };
        rig.Processes.Register("claude", claude.Play);
        rig.Processes.Register("codex", codex.Play);
        var (id, _) = await rig.Start("go");
        await Settled(rig, id, 1);
        claude.Verify();
        await rig.Call(Move, id);
        await Settled(rig, id, 2);
        codex.Verify();
        Assert.Equal(("deny", "decline"), (Behaviour(claude), decision));
    }
}
