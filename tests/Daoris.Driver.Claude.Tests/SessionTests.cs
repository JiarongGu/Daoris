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
        var input = JsonNode.Parse(FirstInput.GetRawText())!;
        input["message"]!["content"] = "[instructions]\n\n\ngo";
        var lines = FirstLimit.Lines.ToArray();
        lines[4] = lines[4] with { Wire = input.ToJsonString() };
        var replay = new Replay(FirstLimit with { Lines = lines });
        var next = new Replay(Tape([.. Handshake, User(@"[instructions]\n\n\n[brief]\ngo\n\ncontinue"), Ran, Yield]));
        var launches = 0;
        rig.Processes.Register("claude", (io, ct) => (++launches == 1 ? replay : next).Play(io, ct));
        var (id, _) = await rig.Start("go");
        await rig.Until(m => m.Message.Kind == Closed || Rig.Became(id, SessionState.WaitingOnPerson)(m));
        replay.Verify();
        next.Verify();
        var record = rig.Record();
        var reading = Rig.Body(Assert.Single(record, Rig.Written(AccountUsed, id).Invoke));
        Assert.Equal("day", reading["account"]!.ToString());
        Assert.Equal("rejected", reading["quota"]!["status"]!.ToString());
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1797660000), reading["quota"]!["resets"]!.GetValue<DateTimeOffset>());
        Assert.Single(record, Rig.Written(spare ? Moved : Waiting, id).Invoke);
        if (spare)
        {
            var launch = record.Last(m => m.Message.Kind == HalProtocol.Start);
            Assert.Contains("CLAUDE_CONFIG_DIR=/homes/night", Assert.IsType<Value.Texts>(launch.Message.Attrs[HalProtocol.AttrNames.Env]).V);
        }
        await using var again = await rig.Restart();
        var account = again.Service.Accounts[("claude", "day")];
        Assert.Equal("rejected", account.Quota!.Status);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1797660000), account.LimitedUntil);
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
    public async Task Hal_ends_the_resident_tree_and_two_restarts_record_one_loss_without_a_kill()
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
        Assert.DoesNotContain(record, m => m.Message.Kind == HalProtocol.KillTree);
    }

    [Fact]
    public async Task The_next_message_after_lost_reopens_the_session_on_Claude()
    {
        await using var rig = await Open();
        var id = await ThroughRetry(rig);
        await using var again = await rig.Restart();
        var next = new Replay(Tape([.. Handshake, User(@"[instructions]\n\n\n[brief]\ngo\n\n[continue]\ncontinue\n\nagain"), Ran, Yield]));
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
