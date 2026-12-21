using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Runtime.Tests.WaitFixture;

namespace Daoris.Runtime.Tests;

/// <summary>The person hands a session's unfinished work to the next cast its role allows (note 41).</summary>
public sealed class HandOverTests
{
    readonly Scripted builder = Held(), other = Held("second");

    static string Next(string next) => Accounts.Replace("\"provider\": \"scripted\"", $$""" "provider":"scripted","next":[{{next}}] """);

    static Func<Stored, bool> After(long seq, Func<Stored, bool> waited) => m => m.Seq > seq && waited(m);

    async Task<long> Yield(Rig rig, string id, Scripted driver, string said, long after = 0)
    {
        driver.Current.Text(said);
        driver.Current.End("yielded");
        return (await rig.Until(After(after, Rig.Became(id, SessionState.WaitingOnPerson))))[^1].Seq;
    }

    [Fact]
    public async Task The_next_maker_continues_the_same_session_with_the_persons_reply_after_the_old_run_has_closed()
    {
        await using var rig = await Rig.Open(Next("""{"provider":"second"}"""), null, builder, other);
        var id = await rig.Running();
        var waiting = await Yield(rig, id, builder, "which colour?");
        await rig.Call(Say, id, "the blue one");
        await rig.Ran(id, 2);
        var busy = await rig.Call(Move, id);
        Assert.Contains("a turn of it is running", busy.Reply!.Message.Text);
        await Yield(rig, id, builder, "noted, blue", waiting);

        var answer = await rig.Call(Move, id);

        Assert.Equal(CarriedOut, answer.Reply?.Message.Kind);
        var moved = await Decision(rig, id, Moved);
        var body = Rig.Body(moved);
        Assert.Equal(("scripted", "second", true), (body["from"]!["provider"]!.ToString(), body["to"]!["provider"]!.ToString(), body["byPerson"]!.GetValue<bool>()));
        var started = (await rig.Until(After(moved.Seq, Rig.Written(TurnStarted, id))))[^1];
        var start = Assert.Single(other.Starts);
        Assert.Equal(["build", "which colour?", "the blue one", "noted, blue"], start.Window.Where(e => e.Kind != Entry.Instructions).Select(e => e.Text));
        Assert.Equal(Entry.Continue, Assert.Single(other.Turns).Input.Kind);
        var first = builder.Starts.Single();
        Assert.Equal((first.Session, first.Folder, first.Harness), (start.Session, start.Folder, start.Harness));
        Assert.Equal(first.Doors.Keys, start.Doors.Keys);
        var record = rig.Record();
        var closed = record.Single(Rig.Written(RunClosed, id));
        var opening = record.Last(Rig.Written(RunOpened, id));
        Assert.True(moved.Seq < closed.Seq && closed.Seq < opening.Seq && opening.Seq < started.Seq);
        Assert.Equal(2, builder.Turns.Count);
    }

    [Theory]
    [InlineData(null, "names no other cast")]
    [InlineData("""{"provider":"second","account":"off"}""", "second/model-that-ran is not ready: no account ready")]
    [InlineData("""{"provider":"scripted"}""", "is the cast already working")]
    public async Task Without_a_ready_cast_the_hand_over_is_refused_with_why_and_the_session_goes_on(string? next, string why)
    {
        var settings = next is null ? Accounts : Next(next).Replace("\"name\": \"spare\"", "\"name\": \"spare\", \"enabled\": false");
        await using var rig = await Rig.Open(settings, null, builder, other);
        var id = await rig.Running(cast: new(Rig.Provider, Account: "day"));
        await Yield(rig, id, builder, "done for now");

        var refused = await rig.Call(Move, id);

        Assert.Equal(Refused, refused.Reply?.Message.Kind);
        Assert.True(refused.Reply!.Message.Text!.Contains(why), refused.Reply.Message.Text);
        Assert.Contains("goes on as it was", refused.Reply.Message.Text);
        Assert.Equal(Value.Of(next is null ? "none" : "unavailable"), refused.Reply.Message.Attrs["move"]);
        await rig.Call(Say, id, "carry on");
        await rig.Ran(id, 2);
        Assert.Equal("carry on", builder.Turns.Last().Input.Text);
        Assert.Empty(other.Starts);
        Assert.DoesNotContain(rig.Record(), Rig.Written(Moved, id).Invoke);
    }

    [Fact]
    public async Task A_parked_session_whose_run_has_ended_hands_over_from_its_record()
    {
        await using var rig = await Rig.Open(Next("""{"provider":"second"}"""), null, builder, other);
        var id = await rig.Running();
        await Yield(rig, id, builder, "drafted");
        await Park(rig, id);

        Assert.Equal(CarriedOut, (await rig.Call(Move, id)).Reply?.Message.Kind);

        await rig.Until(Rig.Written(TurnStarted, id) is var started ? m => started(m) && Rig.Body(m)["run"]!.GetValue<int>() == 2 : null!);
        Assert.Equal(["build", "drafted"], Assert.Single(other.Starts).Window.Where(e => e.Kind != Entry.Instructions).Select(e => e.Text));
        Assert.Equal(Entry.Continue, Assert.Single(other.Turns).Input.Kind);
        Assert.Single(builder.Starts);
    }

    [Fact]
    public async Task A_waiting_session_can_change_after_restart_without_a_live_consumer()
    {
        await using var rig = await Rig.Open(Next("""{"provider":"second"}"""), null, builder, other);
        var id = await rig.Running();
        await Yield(rig, id, builder, "drafted");
        await Park(rig, id);
        await using var again = await rig.Restart();
        var moved = await again.Call(Move, id).WaitAsync(TimeSpan.FromSeconds(6));
        Assert.True(moved.Reply!.Message.Kind == CarriedOut, moved.Reply.Message.Text);
        await again.Ran(id, 2);
        Assert.Equal(id, Assert.Single(other.Starts).Session);
    }

    [Fact]
    public void A_new_cast_that_cannot_be_prepared_returns_the_work_to_the_cast_it_left()
    {
        Cast from = new("scripted", "asked", "day"), to = new("second", "asked");
        var s = Rig.Fold(new Session("s") { Role = "builder", Consumer = 7 },
            new SessionFact.Moved("s", from, to, LimitStep.Agent, false, []) { ByPerson = true });

        var step = Machine.On(s, null, new Input.Unprepared("second needs sign-in"));

        var back = Assert.IsType<SessionFact.Moved>(Assert.Single(step.Written));
        Assert.Equal((to, from, "second needs sign-in", false), (back.From, back.To, back.Back, back.ByPerson));
        Assert.Equal(from, Assert.IsType<Do.Prepare>(Assert.Single(step.Then)).Asked);
        var again = Machine.On(Rig.Fold(s, back), null, new Input.Unprepared("day needs sign-in"));
        Assert.Contains(again.Written, f => f is SessionFact.Became { State: SessionState.Failed });
    }

    [Theory]
    [InlineData(SessionState.Working, true, "a turn of it is running: interrupt it first")]
    [InlineData(SessionState.Starting, false, "it is not waiting for you")]
    [InlineData(SessionState.Stopped, false, "it is stopped")]
    [InlineData(SessionState.WaitingOnPerson, false, null)]
    public void Only_a_session_waiting_for_the_person_can_be_handed_over(SessionState state, bool turning, string? why)
    {
        var run = new SessionFact.RunOpened("s", 1, new("scripted"), null, Opening.Cold, Seeding.Native, [], 100, 0);
        var s = new Session("s") { State = state, Turning = turning, Resident = true, Runs = [run] };
        Assert.Equal(why, Machine.Refusal(s, new Verb.Move()));
    }
}
