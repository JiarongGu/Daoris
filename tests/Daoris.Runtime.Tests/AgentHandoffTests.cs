using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Runtime.Tests.WaitFixture;

namespace Daoris.Runtime.Tests;

/// <summary>An agent hands its own unfinished work to another cast its role allows, through hand_over (note 41).</summary>
public sealed class AgentHandoffTests
{
    readonly Scripted builder = Held(), other = Held("second");

    /// <summary>The role declares hand_over and its next casts; nothing else offers it.</summary>
    static string Settings(string? next, bool door = true)
    {
        var settings = next is null ? Accounts : Accounts.Replace("\"provider\": \"scripted\"", $$""" "provider":"scripted","next":[{{next}}] """);
        return door ? settings.Replace("\"doors\": {", """ "doors": { "hand_over": { "kind": "act.hand_over@1", "is": "tool" },""") : settings;
    }

    const string Both = """{"provider":"second"},{"provider":"scripted"}""";

    static Func<Stored, bool> After(long seq, Func<Stored, bool> waited) => m => m.Seq > seq && waited(m);

    static async Task<long> Yield(Rig rig, string id, Scripted driver, string said, long after = 0)
    {
        driver.Current.Text(said);
        driver.Current.End("yielded");
        return (await rig.Until(After(after, Rig.Became(id, SessionState.WaitingOnPerson))))[^1].Seq;
    }

    static async Task<System.Text.Json.Nodes.JsonNode> HandOver(Rig rig, string id, Scripted driver, int run, int turn, string text, long after)
    {
        driver.Current.Report(new Report.ActProposed(new(run, turn, "over"), ActClass.Door, HandOverDoor, JsonSerializer.Serialize(new { text })));
        return Rig.Body((await rig.Until(After(after, Rig.Written(ActOutcome, id))))[^1]);
    }

    [Fact]
    public async Task The_agent_hands_its_work_to_the_next_cast_with_what_it_did_and_what_the_person_said()
    {
        await using var rig = await Rig.Open(Settings(Both), null, builder, other);
        var id = await rig.Running();
        Assert.Contains(HandOverDoor, builder.Starts.Single().Doors.Keys);
        var waiting = await Yield(rig, id, builder, "which colour?");
        await rig.Call(Say, id, "the blue one");
        await rig.Ran(id, 2);

        var outcome = await HandOver(rig, id, builder, 1, 2, "framed the wall; left: paint it blue", waiting);
        Assert.Equal("done", outcome["end"]!.GetValue<string>());

        var moved = Rig.Body(await Decision(rig, id, Moved, waiting));
        Assert.Equal(("scripted", "second", true), (moved["from"]!["provider"]!.ToString(), moved["to"]!["provider"]!.ToString(),
            moved["byAgent"]!.GetValue<bool>()));
        Assert.Null(moved["byPerson"]);
        await rig.Until(m => Rig.Written(TurnStarted, id)(m) && Rig.Body(m)["run"]!.GetValue<int>() == 2);
        var start = Assert.Single(other.Starts);
        var said = start.Window.Where(e => e.Kind != Entry.Instructions).Select(e => e.Text).ToList();
        Assert.Equal(["build", "which colour?", "the blue one"], said.Take(3));
        var input = Assert.Single(other.Turns).Input;
        Assert.Equal(Entry.Continue, input.Kind);
        Assert.Contains("framed the wall; left: paint it blue", input.Text);
        // Both casts of the role have now worked on it: the second may finish but cannot hand it back.
        Assert.DoesNotContain(HandOverDoor, start.Doors.Keys);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Subject == id && m.Message.Kind == Move);
        Assert.Single(builder.Starts);
    }

    [Fact]
    public async Task A_hand_over_from_the_second_cast_back_to_the_first_is_refused_and_says_to_finish()
    {
        await using var rig = await Rig.Open(Settings(Both), null, builder, other);
        var id = await rig.Running();
        await HandOver(rig, id, builder, 1, 1, "half done", 0);
        await Decision(rig, id, Moved);
        var started = (await rig.Until(m => Rig.Written(TurnStarted, id)(m) && Rig.Body(m)["run"]!.GetValue<int>() == 2))[^1];
        var second = started.Seq;

        var refused = await HandOver(rig, id, other, 2, Rig.Body(started)["turn"]!.GetValue<int>(), "back to you", second);

        Assert.Equal("refused", refused["end"]!.GetValue<string>());
        Assert.Contains("finish", refused["result"]!["text"]!.GetValue<string>());
        await rig.Until(After(second, Rig.Became(id, SessionState.WaitingOnPerson)));
        Assert.Single(rig.Record(), Rig.Written(Moved, id).Invoke);
        Assert.Single(builder.Starts);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(Both, false)]
    public async Task The_tool_is_offered_only_where_the_role_declares_it_and_names_a_cast_still_to_work_on_it(string? next, bool door)
    {
        await using var rig = await Rig.Open(Settings(next, door), null, builder, other);
        await rig.Running();
        Assert.DoesNotContain(HandOverDoor, builder.Starts.Single().Doors.Keys);
    }

    [Fact]
    public async Task A_reply_for_the_next_turn_is_never_swallowed_as_an_in_turn_steer()
    {
        var writer = new Scripted(Rig.Provider, new TaskCompletionSource().Task, midTurn: true);
        await using var rig = await Rig.Open(Accounts, null, writer);
        var id = await rig.Running();
        var reply = await rig.Window.CallAsync(new Message(Say, id) { Request = true, Deadline = DateTimeOffset.MaxValue,
            Body = "answers", Attrs = Attrs.None.With("delivery", "next") });
        Assert.Equal(CarriedOut, reply.Reply!.Message.Kind);
        Assert.Empty(writer.Heard);
        writer.Current.End("yielded");
        Assert.Equal("answers", (await rig.Input(id, 2, writer)).Text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_handover_note_itself_must_fit_the_new_model(bool large)
    {
        var next = """{"provider":"second","model":"model-asked"}""" + (large ? """,{"provider":"second","model":"model-that-ran"}""" : "");
        await using var rig = await Rig.Open(Settings(next), null, builder, other);
        var id = await rig.Running();
        var outcome = await HandOver(rig, id, builder, 1, 1, new string('a', 80000), 0);
        Assert.Equal("done", outcome["end"]!.GetValue<string>());
        var end = (await rig.Until(m => m.Message.Subject == id && (m.Message.Kind == Moved ||
            m.Message.Kind == TurnStarted && Rig.Body(m)["turn"]!.GetValue<int>() == 2)))[^1];
        Assert.Equal(large ? Moved : TurnStarted, end.Message.Kind);
        if (large)
        {
            await rig.Ran(id, 2);
            Assert.Equal("model-that-ran", Assert.Single(other.Starts).Cast.Model);
        }
        else Assert.Empty(other.Starts);
    }

    [Fact]
    public async Task When_no_account_can_take_the_work_the_sender_continues_once_without_asking_the_person()
    {
        await using var rig = await Rig.Open(Settings("""{"provider":"second","account":"off"}"""), null, builder, other);
        var id = await rig.Running();
        var outcome = await HandOver(rig, id, builder, 1, 1, "only the title remains", 0);
        Assert.Equal("done", outcome["end"]!.GetValue<string>());
        var next = (await rig.Until(m => Rig.Written(TurnStarted, id)(m) && Rig.Body(m)["turn"]!.GetValue<int>() == 2
            || Rig.Became(id, SessionState.WaitingOnPerson)(m)))[^1];
        Assert.Equal(TurnStarted, next.Message.Kind);
        await rig.Ran(id, 2);
        Assert.Contains("finish", builder.Turns.Last().Input.Text);
        var retry = await HandOver(rig, id, builder, 1, 2, "only the title remains", next.Seq);
        Assert.Equal("refused", retry["end"]!.GetValue<string>());
        Assert.Empty(other.Starts);
    }

    [Fact]
    public async Task An_empty_hand_over_is_refused_and_the_session_goes_on()
    {
        await using var rig = await Rig.Open(Settings(Both), null, builder, other);
        var id = await rig.Running();

        var refused = await HandOver(rig, id, builder, 1, 1, "", 0);

        Assert.Equal("refused", refused["end"]!.GetValue<string>());
        await Yield(rig, id, builder, "still mine");
        Assert.DoesNotContain(rig.Record(), Rig.Written(Moved, id).Invoke);
        Assert.Empty(other.Starts);
    }

    [Theory]
    [InlineData(SessionState.Working, false, true)]
    [InlineData(SessionState.Working, true, false)]
    [InlineData(SessionState.Stopping, false, false)]
    public void The_turn_that_made_the_hand_over_moves_the_work_only_when_it_ends_of_itself(SessionState state, bool interrupted, bool moves)
    {
        Cast from = new("scripted", "asked"), to = new("second", "asked");
        var run = new SessionFact.RunOpened("s", 1, from, null, Opening.Cold, Seeding.Native, [], 100, 0);
        var call = new Entry(3, Entry.ActResult, "taken", Act: new(1, 1, "over"))
            { Call = new(ActClass.Door, HandOverDoor, """{"text":"half done"}""", ActEnd.Done) };
        var s = new Session("s") { Role = "builder", State = state, Turning = true, Resident = true, Run = 1, Turn = 1, Runs = [run],
            Entries = [new(1, Entry.Instructions, ""), new(2, Entry.Brief, "build"), call] };
        var ended = new SessionFact.TurnEnded("s", 1, 1, null, interrupted ? "interrupted" : "yielded");
        var move = new SessionFact.Moved("s", from, to, LimitStep.Agent, false, []) { ByAgent = true };

        var step = Machine.On(s, null, new Input.LimitDecided(new Input.FromRun(1, ended), new MovePlan.Decision(move, null)));

        Assert.Equal(moves, step.Written.Contains(move));
        if (moves)
            Assert.Contains(step.Written.OfType<SessionFact.Entered>(), e => e.Entry.Kind == Entry.Continue && e.Entry.Text.Contains("half done"));
    }

    [Fact]
    public void A_replacement_remembers_every_writer_including_a_limit_move_after_the_handover()
    {
        var table = new SessionTable(StringComparer.Ordinal);
        var seq = 0;
        void Fold(SessionFact fact) => table = table.Fold(fact, ++seq);
        Cast from = new("a"), next = new("b"), spare = new("c");
        void Run(int n, Cast cast) => Fold(new SessionFact.RunOpened("s", n, cast, null, Opening.Cold, Seeding.Native, [], 100, 0));
        Fold(new SessionFact.Requested("s", "builder", new(), "/work", "build", null));
        Run(1, from);
        Fold(new SessionFact.Moved("s", from, next, LimitStep.Agent, false, []) { ByAgent = true });
        Fold(new SessionFact.Entered("s", new(1, Entry.Continue, "half done")));
        Run(2, next);
        Fold(new SessionFact.Moved("s", next, spare, LimitStep.Agent, false, []));
        Run(3, spare);
        Fold(new SessionFact.Requested("replacement", "builder", new(), "/work", "build", null) { Previous = "s" });
        var worked = HandOffs.Worked(table.Sessions["replacement"], next, _ => null);
        Assert.True(worked.SetEquals([("a", null), ("b", null), ("c", null)]));
    }

    [Fact]
    public void Cast_used_is_provider_and_model_whatever_the_account()
    {
        Cast a = new("scripted", "m", "day"), b = new("scripted", "m", "spare"), c = new("second", "m");
        Assert.Equal(HandOffs.Used(a, null), HandOffs.Used(b, null));
        Assert.NotEqual(HandOffs.Used(a, null), HandOffs.Used(c, null));
    }
}
