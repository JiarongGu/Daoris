using System.Text;
using System.Text.Json.Nodes;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Driver.Codex.Tests;

public sealed class SessionTests
{
    static JsonNode Settings(params (ActClass Class, string Cell)[] doors)
    {
        var settings = JsonNode.Parse(Rig.Machine(doors: doors))!;
        settings["roles"] = JsonNode.Parse("""{"builder":{"cast":{"provider":"codex"},"env":{"CODEX_HOME":"/cast"}}}""");
        return settings;
    }

    [Theory]
    [InlineData("warm")]
    [InlineData("doors")]
    [InlineData("missing")]
    [InlineData("thread")]
    [InlineData("cwd")]
    [InlineData("thread.cwd")]
    [InlineData("policy")]
    [InlineData("instructions")]
    public async Task A_stopped_session_recalls_its_thread_or_reseeds_once_on_refusal(string scenario)
    {
        var settings = Settings();
        var clock = new FakeClock();
        await using var first = await Rig.Open(new Rig.Recorded(), settings.ToJsonString(), new Policy(Rig.Ending, Retries: 0),
            [new Scripted(Rig.Provider), Server.Driver(clock)], clock: clock).WaitAsync(Patience.Token);
        var server = new Server
        {
            Turns = async s =>
            {
                await s.BeginTurn("[instructions]\n\n\nremember");
                await s.Complete(new { type = "agentMessage", id = "a", text = "violet" });
                await s.Finish();
            }
        };
        await first.Files.CreateFolderAsync(FilePath.Parse("/work/w"));
        first.Processes.Register("codex", server.Play);
        var (id, _) = await first.Start("remember");
        await first.Until(m => Rig.Became(id, SessionState.WaitingOnPerson)(m) || m.Message.Kind is RunClosed or Closed);
        await first.Call(Stop, id);
        server.Verify();

        if (scenario == "doors") settings["defaults"]!["doors"]![Session.Ask] = "allow";
        await using var rig = await first.Restart(machine: settings.ToJsonString());
        server.MissingRollout = scenario == "missing";
        if (scenario is not ("warm" or "doors" or "missing"))
            server.Mismatch = reply =>
            {
                switch (scenario)
                {
                    case "thread": reply["thread"]!["id"] = "foreign"; break;
                    case "cwd": reply["cwd"] = "/other"; break;
                    case "thread.cwd": reply["thread"]!["cwd"] = "/other"; break;
                    case "policy": reply["approvalPolicy"] = "never"; break;
                    case "instructions": reply["instructionSources"] = new JsonArray("/other/AGENTS.md"); break;
                }
            };
        server.Turns = async s =>
        {
            await s.BeginTurn(scenario == "warm" ? "recall" : "[Conversation history including previous requests and replies]\n[instructions]\n\n\n[brief]\nremember\n\n[text]\nviolet\n\n[End of history. The current message to answer follows.]\nrecall");
            await s.Send(Rows.Tier("changed", null));
            await s.Complete(new { type = "agentMessage", id = "b", text = "violet" });
            await s.Finish();
        };
        rig.Processes.Register("codex", server.Play);
        await rig.Call(Resume, id);
        var opened = (await rig.Until(m => m.Message.Subject == id && m.Message.Kind is RunOpened or Closed))[^1];
        server.Verify();
        Assert.Equal(scenario == "warm" ? "warm" : "refused", Rig.Body(opened)["how"]?.ToString());
        Assert.Equal(scenario is "warm" or "doors" ? 2 : 3, server.Launches);
        Assert.Equal(scenario == "doors" ? 0 : 1, server.Resumes);
        if (scenario == "doors") Assert.Contains(Session.Ask, server.Doors);
        var said = await rig.Call(Say, id, "recall");
        Assert.Equal(CarriedOut, said.Reply?.Message.Kind);
        var messages = await rig.Until(m => m.Seq > said.Seq && m.Message.Subject == id && m.Message.Kind is TurnEnded or RunClosed);
        server.Verify();
        Assert.True(messages[^1].Message.Kind == TurnEnded, messages[^1].Message.Body);
        var ran = Rig.Body(messages[^1])["ran"]!;
        Assert.Equal(("changed", null), (ran["model"]?.ToString(), ran["effort"]?.ToString()));
        Assert.Contains(messages.Where(Rig.Written(Entered, id)), m => Rig.Body(m)["entry"]!["text"]!.ToString() == "violet");
        await rig.Call(Stop, id);
        server.Verify();
        Assert.Equal(0, rig.Processes.Alive);
    }

    /// <summary>The helper's door tells the agent what it is and whom its role can name. None of it may follow the effort, or a level changed inside the thread
    /// costs the thread when the desktop opens again (note 207).</summary>
    [Fact]
    public async Task A_level_changed_in_the_thread_keeps_the_thread_through_each_restart()
    {
        var settings = Settings();
        settings["defaults"]!["doors"]![Session.HelperStart] = "allow";
        settings["roles"]!["builder"]!["cast"] = JsonNode.Parse("""
            {"provider":"codex","model":"requested","effort":"medium","next":[{"provider":"codex","model":"requested","effort":"high"},{"provider":"scripted"}]}
            """);
        var clock = new FakeClock();
        var server = new Server();
        await using var first = await Rig.Open(new Rig.Recorded(), settings.ToJsonString(), new Policy(Rig.Ending, Retries: 0),
            [new Scripted(Rig.Provider), Server.Driver(clock)], clock: clock).WaitAsync(Patience.Token);
        await first.Files.CreateFolderAsync(FilePath.Parse("/work/w"));
        Plays("[instructions]\n\n\nremember", "high");
        first.Processes.Register("codex", server.Play);
        var (id, _) = await first.Start("remember");
        await Rests(first, 0);
        await Changes(first, "high");
        Assert.Contains("helper_start", server.Doors);

        await using var second = await first.Restart();
        await GoesOn(second, "high", "medium");
        await using var third = await second.Restart();
        await GoesOn(third, "medium", "high");
        Assert.Equal((3, 2), (server.Launches, server.Resumes));
        Assert.Equal(0, third.Processes.Alive);

        // Two turns in one process, the level changed between them.
        void Plays(string opening, string then) => server.Turns = async s =>
        {
            await Turn("a", opening);
            await EffortTests.Moves(s, then);
            await Turn("b", "harder");

            async Task Turn(string turn, string text)
            {
                s.TurnId = $"{server.Launches}{turn}";
                await s.BeginTurn(text);
                await s.Complete(new { type = "agentMessage", id = turn, text = "violet" });
                await s.Finish();
            }
        };

        async Task Rests(Rig rig, long after)
        {
            var last = (await rig.Until(m => m.Seq > after && (Rig.Became(id, SessionState.WaitingOnPerson)(m) || m.Message.Kind is RunClosed or Closed)))[^1];
            server.Verify();
            Assert.True(Rig.Became(id, SessionState.WaitingOnPerson)(last), last.Message.Body);
        }

        async Task Says(Rig rig, string text)
        {
            var said = await rig.Call(Say, id, text);
            Assert.Equal(CarriedOut, said.Reply?.Message.Kind);
            await Rests(rig, said.Seq);
        }

        async Task Changes(Rig rig, string level)
        {
            Assert.Equal(CarriedOut, (await rig.MoveTo(id, new("codex", "requested", level))).Reply?.Message.Kind);
            await Says(rig, "harder");
            await rig.Call(Stop, id);
            server.Verify();
        }

        async Task GoesOn(Rig rig, string at, string then)
        {
            Plays("recall", then);
            rig.Processes.Register("codex", server.Play);
            var asked = await rig.Call(Resume, id);
            var opened = Rig.Body((await rig.Until(m => m.Seq > asked.Seq && m.Message.Subject == id && m.Message.Kind is RunOpened or Closed))[^1]);
            server.Verify();
            Assert.Equal(("warm", at), (opened["how"]?.ToString(), opened["expects"]?["effort"]?.ToString()));
            await Says(rig, "recall");
            await Changes(rig, then);
        }
    }

    // Use the server's machine so we can withhold an exit receipt after it checks EOF.
    sealed class OnServer(IDriver driver, Server server) : IDriver
    {
        public Card Describe() => driver.Describe();
        public Task<IRun> Open(RunStart start, IRunSink sink, IMachine machine, CancellationToken ct) =>
            driver.Open(start, sink, server.Machine, ct);
    }

    [Theory]
    [InlineData("cold reseed")]
    [InlineData("missing turns")]
    public async Task A_continuation_that_dies_opening_without_an_exit_code_still_gets_its_retry(string opening)
    {
        var clock = new FakeClock();
        var policy = new Policy(Rig.Ending, Retries: 2);
        var server = new Server { Exit = 17, Turns = s => s.BeginTurn("[instructions]\n\n\ngo") };
        await using var machine = server.Machine;
        await using var rig = await Rig.Open(new Rig.Recorded(), Settings().ToJsonString(), policy,
            [new Scripted(Rig.Provider), new OnServer(Server.Driver(clock), server)], clock: clock).WaitAsync(Patience.Token);
        var (id, _) = await rig.Start("go");
        var first = (await rig.Until(Rig.Written(RunClosed, id)))[^1];
        server.Verify();
        Assert.Equal(17, Rig.Body(first)["exit"]!.GetValue<int>());

        server.Exit = null;
        server.MissingRollout = opening == "cold reseed";
        server.MissingTurns = opening == "missing turns";
        server.Preparing = _ =>
        {
            server.RejectHome = server.Resumes > 0; // Only the cold launch after the refusal.
            server.LoseExit = server.RejectHome || server.MissingTurns;
        };
        await rig.Advance(policy.Backoff);
        var end = (await rig.Until(m => m.Seq > first.Seq && m.Message.Kind is RunClosed or Closed))[^1];
        server.Verify();
        Assert.Equal((1, server.MissingRollout ? 3 : 2), (server.Resumes, server.Launches));
        Assert.Equal(RunClosed, end.Message.Kind);
        Assert.Null(Rig.Body(end)["exit"]);
        Assert.Equal("death", Rig.Body(end)["cause"]!.ToString());
        Assert.DoesNotContain(rig.Store.Commits.Single(c => c.Messages.Contains(end)).Messages, Rig.Written(Closed, id).Invoke);
        server.MissingRollout = server.MissingTurns = false;
        server.Preparing = null;
        server.RejectHome = server.LoseExit = false;
        server.Turns = s => s.BeginTurn("continue");
        await rig.Advance(policy.Backoff);
        await rig.Ran(id, 2);
    }

    [Theory]
    [InlineData("prompt")]
    [InlineData("allow")]
    public async Task The_role_launches_in_its_configured_home_and_only_a_checked_project_takes_a_turn(string decision)
    {
        // A rule that allows a command would let it past the question this role has for the person.
        var settings = Settings(decision == "allow" ? [(ActClass.Write, "ask")] : []);
        var clock = new FakeClock();
        await using var rig = await Rig.Open(new Rig.Recorded(), settings.ToJsonString(), new Policy(Rig.Ending, Retries: 0),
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
            Assert.Contains("command rule", Rig.Body(messages[^1])["reason"]!.GetValue<string>());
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
