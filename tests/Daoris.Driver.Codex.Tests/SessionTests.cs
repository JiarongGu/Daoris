using System.Text;
using System.Text.Json.Nodes;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.RuntimeService;

namespace Daoris.Driver.Codex.Tests;

public sealed class SessionTests
{
    [Theory]
    [InlineData("prompt")]
    [InlineData("allow")]
    public async Task The_role_launches_in_its_configured_home_and_only_a_checked_project_takes_a_turn(string decision)
    {
        var settings = JsonNode.Parse(Rig.Machine())!;
        settings["roles"] = JsonNode.Parse("""{"builder":{"cast":{"provider":"codex"},"env":{"CODEX_HOME":"/cast"}}}""");
        var clock = new FakeClock();
        await using var rig = await Rig.Open(new Rig.Recorded(), settings.ToJsonString(), new Policy(1, Rig.Ending, Retries: 0),
            [new Scripted(Rig.Provider), Server.Driver(clock)], clock: clock).WaitAsync(Patience.Token);
        var rules = FilePath.Parse("/work/w/.codex/rules");
        await rig.Files.CreateFolderAsync(rules);
        await rig.Files.WriteWholeAsync(rules / "work.rules", Encoding.UTF8.GetBytes($"prefix_rule(pattern=['a'], decision='{decision}')"));
        await rig.Files.WriteWholeAsync(rules / "ignore.txt", "not a rule"u8.ToArray());
        var server = new Server
        {
            Turns = async s =>
            {
                await s.BeginTurn("[instructions]\n\n\ngo");
                await s.Complete(new { type = "agentMessage", id = "a", text = "violet" });
                await s.Finish();
            }
        };
        rig.Processes.Register("codex", server.Play);
        var (id, _) = await rig.Start("go");
        var messages = await rig.Until(m => Rig.Became(id, SessionState.WaitingOnPerson)(m) || m.Message.Kind is RunClosed or Closed);
        server.Verify();
        if (decision == "allow")
        {
            Assert.DoesNotContain(messages, Rig.Written(RunOpened, id).Invoke);
            Assert.Contains("allow rule", Rig.Body(messages[^1])["reason"]!.GetValue<string>());
        }
        else
        {
            Assert.Equal([Session.HandBack], server.Doors);
            var end = Rig.Body(messages.Single(Rig.Written(TurnEnded, id)));
            Assert.Equal(("yielded", "actual"), (end["reason"]!.ToString(), end["ran"]!["model"]!.ToString()));
            Assert.Contains(messages.Where(Rig.Written(Entered, id)), m => Rig.Body(m)["entry"]!["text"]!.ToString() == "violet");
            Assert.Equal(1, rig.Processes.Alive);
            Assert.Equal(CarriedOut, (await rig.Call(Stop, id)).Reply?.Message.Kind);
        }
        server.Verify();
        var record = rig.Record();
        var start = record.Single(m => m.Message.Kind == HalProtocol.Start);
        Assert.Equal(Rig.Body(record.Single(Rig.Written(Opened, id)))["consumer"]!.GetValue<long>(), start.From);
        Assert.Contains("CODEX_HOME=/cast", Assert.IsType<Value.Texts>(start.Message.Attrs[HalProtocol.AttrNames.Env]).V);
        var exit = record.Single(m => m.Message.Kind == HalProtocol.ProcEnded && m.Message.Re == start.Seq);
        if (decision == "prompt")
            Assert.Equal(exit.Message.Subject, Rig.Body(record.Single(Rig.Written(RunOpened, id)))["tree"]!.ToString());
        Assert.Equal(0, Rig.Body(record.Single(Rig.Written(RunClosed, id)))["exit"]!.GetValue<int>());
        Assert.Equal(0, rig.Processes.Alive);
    }
}
