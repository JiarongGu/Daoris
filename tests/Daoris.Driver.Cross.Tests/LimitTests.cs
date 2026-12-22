using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Driver.Claude;
using Daoris.Driver.Claude.Tests;
using Daoris.Driver.Codex;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;
using Daoris.Runtime.Protocol;
using static Daoris.Driver.Claude.Tests.Recordings;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Driver.Cross.Tests;

public sealed class LimitTests
{
    static async Task<Rig> Open()
    {
        var settings = JsonNode.Parse(Rig.Machine())!;
        settings["defaults"]!["cast"] = JsonNode.Parse("""
            {"provider":"claude","model":"first","effort":"high","next":[
                {"provider":"codex","model":"middle","effort":"low"},
                {"provider":"claude","model":"return","effort":"medium"}]}
            """);
        settings["defaults"]!["env"] = new JsonObject { ["PATH"] = "/tools" };
        settings["accounts"] = JsonNode.Parse("""
            {"claude":[{"name":"day","env":{"CLAUDE_CONFIG_DIR":"/homes/day"}}],
             "codex":[{"name":"second","env":{"CODEX_HOME":"/cast"}}]}
            """);
        var clock = new FakeClock { Now = ClaudeReset.AddMinutes(-10) };
        var claude = new ClaudeDriver("/account", [new("first", 200_000), new("return", 200_000)], clock);
        var codex = new CodexDriver([new("middle", 200_000)], clock);
        var rig = await Rig.Open(new Rig.Recorded(), settings.ToJsonString(), new Policy(Rig.Ending),
            [new Scripted(Rig.Provider), claude, codex], clock: clock).WaitAsync(Patience.Token);
        await rig.Files.CreateFolderAsync(FilePath.Parse("/work/w"));
        return rig;
    }

    [Fact]
    public async Task A_limit_moves_to_Codex_and_its_wait_rearms_once_to_return_to_Claude()
    {
        await using var rig = await Open();
        var first = LimitedClaude();
        var codex = new CodexServer(Patience.Token)
        {
            Turns = async s =>
            {
                await s.BeginTurn("[instructions]\n\n\n[brief]\ngo\n\ncontinue");
                await s.Complete(new { type = "agentMessage", id = "a", text = "progress" });
                await s.Limit(ClaudeReset.AddHours(1));
            }
        };
        rig.Processes.Register("claude", first.Play);
        rig.Processes.Register("codex", codex.Play);
        var (id, _) = await rig.Start("go");
        var moved = await WaitFixture.Decision(rig, id, Moved);
        var waiting = await WaitFixture.Decision(rig, id, Waiting, moved.Seq);
        first.Verify();
        codex.Verify();
        Assert.Equal("claude", Rig.Body(waiting)["onReset"]!["to"]!["provider"]!.ToString());
        var original = Assert.Single(rig.Record(), Rig.Written(Reset, id).Invoke).Message;
        Assert.Equal(ClaudeReset.AddSeconds(5), original.Due);

        await using var again = await rig.Restart();
        var back = new Replay(Tape([.. Handshake,
            User(@"[instructions]\n\n\n[brief]\ngo\n\n[continue]\ncontinue\n\n[text]\nprogress\n\ncontinue"), Ran, Yield]));
        again.Processes.Register("claude", back.Play);
        await again.Until(Rig.Written(Opened, id));
        var copy = Assert.Single(again.Record(), m => Rig.Written(Reset, id)(m) && m.Message.About != original.About);
        Assert.Equal(original with { About = WaitFixture.Consumer(again, id) }, copy.Message);
        again.Clock.Now = original.Due!.Value;
        var returning = await WaitFixture.Decision(again, id, Moved);
        await again.Until(m => m.Seq > returning.Seq && (Rig.Became(id, SessionState.WaitingOnPerson)(m) || m.Message.Kind is Closed or RunClosed));
        back.Verify();
        await again.Call(Stop, id);
        back.Verify();
        var record = again.Record();
        Assert.Equal(2, record.Count(Rig.Written(Reset, id)));
        Assert.Equal(["codex", "claude"], record.Where(Rig.Written(Moved, id)).Select(m => Rig.Body(m)["to"]!["provider"]!.ToString()));
        Assert.Equal(["limited", "limited", "yielded"], record.Where(Rig.Written(TurnEnded, id)).Select(m => Rig.Body(m)["reason"]!.ToString()));
        var openings = record.Where(Rig.Written(RunOpened, id)).Select(Rig.Body).ToArray();
        var launches = record.Where(m => m.Message.Kind == HalProtocol.Start).Select(m => m.Message).ToArray();
        Assert.Equal(3, openings.Length);
        Assert.Equal(3, launches.Length);
        Check(0, new("claude", "first", "high", "day"), "CLAUDE_CONFIG_DIR=/homes/day");
        Check(1, new("codex", "middle", "low", "second"), "CODEX_HOME=/cast");
        Check(2, new("claude", "return", "medium", "day"), "CLAUDE_CONFIG_DIR=/homes/day");
        Assert.Equal(0, again.Processes.Alive);

        void Check(int i, Cast cast, string home)
        {
            Assert.Equal("cold", openings[i]["how"]!.ToString());
            Assert.Equal(cast, openings[i]["cast"].Deserialize<Cast>(JsonSerializerOptions.Web));
            var launch = launches[i];
            Assert.Equal(cast.Provider, launch.Subject);
            var env = Assert.IsType<Value.Texts>(launch.Attrs[HalProtocol.AttrNames.Env]).V;
            Assert.Equal(home, Assert.Single(env, pair => pair.StartsWith("CODEX_HOME=") || pair.StartsWith("CLAUDE_CONFIG_DIR=")));
            if (cast.Provider == "claude")
            {
                var args = Assert.IsType<Value.Texts>(launch.Attrs[HalProtocol.AttrNames.Args]).V.ToArray();
                string Option(string flag) => args[Array.IndexOf(args, flag) + 1];
                Assert.Equal((cast.Model, cast.Effort), (Option("--model"), Option("--effort")));
            }
            else Assert.Equal((cast.Model, cast.Effort),
                (codex.ThreadSettings.Name("model"), codex.ThreadSettings.Field("config").Name("model_reasoning_effort")));
        }
    }
}
