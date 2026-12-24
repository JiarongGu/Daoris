using System.Text.Json.Nodes;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;
using static Daoris.Driver.Claude.Tests.Recordings;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Driver.Claude.Tests;

public sealed class SessionTests
{
    static readonly Policy Policy = new(Rig.Ending);

    static async Task<Rig> Open(bool accounts = false, bool spare = false)
    {
        var settings = JsonNode.Parse(Rig.Machine())!;
        settings["defaults"]!["cast"]!["provider"] = "claude";
        settings["defaults"]!["env"] = new JsonObject { ["PATH"] = "/tools" };
        if (accounts)
        {
            settings["accounts"] = JsonNode.Parse("""{"claude":[{"name":"day","env":{"CLAUDE_CONFIG_DIR":"/homes/day"}}]}""");
            if (spare) settings["accounts"]!["claude"]!.AsArray().Add(JsonNode.Parse("""{"name":"night","env":{"CLAUDE_CONFIG_DIR":"/homes/night"}}"""));
            settings["defaults"]!["env"]!["CLAUDE_CONFIG_DIR"] = "/ordinary";
        }
        var clock = new FakeClock();
        var rig = await Rig.Open(new Rig.Recorded(), settings.ToJsonString(), Policy,
            [new Scripted(Rig.Provider), RunTests.CreateDriver(clock)], clock: clock).WaitAsync(Patience.Token);
        await rig.Files.CreateFolderAsync(FilePath.Parse("/work/w"));
        return rig;
    }

    // A run whose tape the driver left is tried again after a pause, on a clock that only the test moves.
    static async Task<List<Stored>> Playing(Task<List<Stored>> wait, params Replay[] tapes)
    {
        await await Task.WhenAny([wait, .. tapes.Select(tape => tape.Strayed)]);
        return await wait;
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_recorded_rate_event_reaches_the_account_and_a_move_launches_in_the_next_home(bool spare)
    {
        await using var rig = await Open(accounts: true, spare);
        var replay = LimitedClaude();
        var next = new Replay(Tape([.. Handshake, User(@"[instructions]\n\n\n[brief]\ngo\n\ncontinue"), Ran, Yield]));
        var launches = 0;
        rig.Processes.Register("claude", (io, ct) => (++launches == 1 ? replay : next).Play(io, ct));
        var (id, _) = await rig.Start("go");
        await Playing(rig.Until(m => m.Message.Kind == Closed || Rig.Became(id, SessionState.WaitingOnPerson)(m)), replay, next);
        replay.Verify();
        next.Verify();
        var record = rig.Record();
        var reading = Rig.Body(Assert.Single(record, Rig.Written(AccountUsed, id).Invoke));
        Assert.Equal("day", reading["account"]!.ToString());
        Assert.Equal("rejected", reading["quota"]!["status"]!.ToString());
        Assert.Equal(ClaudeReset, reading["quota"]!["resets"]!.GetValue<DateTimeOffset>());
        Assert.Single(record, Rig.Written(spare ? Moved : Waiting, id).Invoke);
        if (spare)
        {
            var launch = record.Last(m => m.Message.Kind == HalProtocol.Start);
            Assert.Contains("CLAUDE_CONFIG_DIR=/homes/night", Assert.IsType<Value.Texts>(launch.Message.Attrs[HalProtocol.AttrNames.Env]).V);
        }
        await using var again = await rig.Restart();
        var account = again.Service.Accounts[new("claude", null, Account.Id("/homes/day", null))];
        Assert.Equal(ClaudeReset, account.LimitedUntil);
    }

    static async Task<string> ThroughRetry(Rig rig)
    {
        var id = await ThroughExit(rig);
        var retry = new Replay(Tape([.. Handshake, User(@"[instructions]\n\n\n[brief]\ngo\n\ncontinue"), Ran, Yield]));
        rig.Processes.Register("claude", retry.Play);
        await rig.Advance(Policy.Backoff);
        var ready = await Playing(rig.Until(m => Rig.Became(id, SessionState.WaitingOnPerson)(m) || m.Message.Kind == Closed), retry);
        retry.Verify();
        Assert.Equal(Became, ready[^1].Message.Kind);
        return id;
    }

    [Theory]
    [InlineData(false, "/account")]
    [InlineData(true, "/homes/day")]
    public async Task A_configured_session_launches_in_its_account_home_and_keeps_the_program_exit_and_diagnostic(bool accounts, string home)
    {
        await using var rig = await Open(accounts);
        var id = await ThroughExit(rig);

        var record = rig.Record();
        var start = record.Single(m => m.Message.Kind == HalProtocol.Start);
        Assert.Equal(Rig.Body(record.Single(Rig.Written(Opened, id)))["consumer"]!.GetValue<long>(), start.From);
        var env = Assert.IsType<Value.Texts>(start.Message.Attrs[HalProtocol.AttrNames.Env]).V;
        Assert.Contains("PATH=/tools", env);
        Assert.Contains($"CLAUDE_CONFIG_DIR={home}", env);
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
    public async Task Hal_ends_the_resident_tree_and_two_restarts_record_one_loss()
    {
        await using var rig = await Open();
        var id = await ThroughRetry(rig);
        var resident = Rig.Body(rig.Record().Last(Rig.Written(RunOpened, id)));
        Assert.Equal(1, rig.Processes.Alive);

        await using var again = await rig.Restart();

        Assert.Equal(0, rig.Processes.Alive);
        var record = again.Record();
        var closed = Rig.Body(record.Last(Rig.Written(RunClosed, id)));
        Assert.Equal(resident["run"]!.GetValue<int>(), closed["run"]!.GetValue<int>());
        Assert.Equal("lost", closed["reason"]!.GetValue<string>());
        await using var twice = await again.Restart();
        record = twice.Record();
        Assert.Single(record.Where(Rig.Written(RunClosed, id)), m => Rig.Body(m)["reason"]!.GetValue<string>() == "lost");
    }

    [Fact]
    public async Task The_next_message_after_lost_reopens_the_session_on_Claude()
    {
        await using var rig = await Open();
        var id = await ThroughRetry(rig);
        await using var again = await rig.Restart();
        var next = new Replay(Tape([.. Handshake, User(@"[Conversation history including previous requests and replies]\n[instructions]\n\n\n[brief]\ngo\n\n[continue]\ncontinue\n\n[End of history. The current message to answer follows.]\nagain"), Ran, Yield]));
        again.Processes.Register("claude", next.Play);

        var answer = await again.Call(Say, id, "again");
        Assert.Equal(CarriedOut, answer.Reply?.Message.Kind);
        var ready = await again.Until(m => m.Seq > answer.Seq && (Rig.Became(id, SessionState.WaitingOnPerson)(m) || m.Message.Kind is RunClosed or Closed));

        next.Verify();
        var opened = Rig.Body(ready.Single(m => m.Seq > answer.Seq && Rig.Written(RunOpened, id)(m)));
        Assert.Equal("claude", opened["cast"]!["provider"]!.GetValue<string>());
        Assert.Equal(next.Session, opened["mark"]!.GetValue<string>());
        Assert.True(ready[^1].Message.Kind == Became, ready[^1].Message.Body);
    }
}
