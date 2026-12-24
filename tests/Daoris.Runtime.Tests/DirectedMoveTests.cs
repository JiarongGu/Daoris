using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Runtime.Tests.WaitFixture;

namespace Daoris.Runtime.Tests;

/// <summary>The person names the maker, the model, the effort or the account a session goes on with (note 194).</summary>
public sealed class DirectedMoveTests
{
    const string Ran = "model-that-ran", Asked = "model-asked";
    readonly Scripted builder = Held(), other = Held("second"), third = Held("third");

    Task<Rig> Open(string? settings = null) => Rig.Open(settings ?? Accounts, null, builder, other, third);

    static string Off(string settings, params string[] accounts) =>
        accounts.Aggregate(settings, (text, name) => text.Replace($"\"name\": \"{name}\"", $"\"name\": \"{name}\", \"enabled\": false"));

    static Cast To(Stored moved, string end = "to") => JsonSerializer.Deserialize<Cast>(Rig.Body(moved)[end]!, JsonSerializerOptions.Web)!;

    static string[] Told(RunStart start) => [.. start.Window.Where(e => e.Kind != Entry.Instructions).Select(e => e.Text)];

    static async Task<Stored> Accepted(Rig rig, string id, Cast to)
    {
        var after = rig.Record()[^1].Seq;
        var reply = (await rig.MoveTo(id, to)).Reply!.Message;
        Assert.True(reply.Kind == CarriedOut, reply.Text);
        return await Decision(rig, id, Moved, after);
    }

    static async Task<string> Refused(Rig rig, string id, Cast to)
    {
        var reply = (await rig.MoveTo(id, to)).Reply!.Message;
        Assert.Equal(RuntimeProtocol.Refused, reply.Kind);
        Assert.DoesNotContain(rig.Record(), Rig.Written(Moved, id).Invoke);
        // Only the role's own order has a word for "nobody is next".
        Assert.Null(reply.Attrs["move"]);
        return reply.Text!;
    }

    // Rests once the new cast has opened, with no turn spent on it.
    static async Task Rests(Rig rig, string id, long after)
    {
        var next = (await rig.Until(m => m.Seq > after && (Rig.Written(TurnStarted, id)(m) || Rig.Became(id, SessionState.WaitingOnPerson)(m))))[^1];
        Assert.True(Rig.Became(id, SessionState.WaitingOnPerson)(next), next.Message.Body);
    }

    [Fact]
    public async Task A_model_the_role_never_named_goes_on_with_the_whole_conversation_and_waits_for_the_persons_words()
    {
        await using var rig = await Open(Next("""{"provider":"second"}"""));
        var id = await rig.Running();
        var waiting = await rig.Yield(id, builder.Current, "which colour?");
        await rig.SayAndRun(id, "the blue one", 2);
        await rig.Yield(id, builder.Current, "noted, blue", waiting);

        var moved = await Accepted(rig, id, new("third", Asked, "low"));

        Assert.Equal((new Cast("third", Asked, "low"), true, false), (To(moved), Rig.Body(moved)["byPerson"]!.GetValue<bool>(), Rig.Body(moved)["pinned"]!.GetValue<bool>()));
        await Rests(rig, id, moved.Seq);
        Assert.Empty(third.Turns);
        await rig.SayAndRun(id, "and the frame?", 3);
        var (first, start) = (builder.Starts.Single(), Assert.Single(third.Starts));
        Assert.Equal(new Cast("third", Asked, "low"), start.Cast);
        Assert.Equal(["build", "which colour?", "the blue one", "noted, blue"], Told(start));
        Assert.Equal(first.Window.Where(e => e.Kind == Entry.Instructions).Select(e => e.Text), start.Window.Where(e => e.Kind == Entry.Instructions).Select(e => e.Text));
        Assert.Equal((first.Session, first.Folder, first.Own), (start.Session, start.Folder, start.Own));
        Assert.Equal(first.Doors.Keys, start.Doors.Keys);
        Assert.Contains("and the frame?", Assert.Single(third.Turns).Input.Text);
        Assert.Empty(other.Starts);
    }

    [Fact]
    public async Task Choosing_a_program_without_a_model_uses_its_own_default()
    {
        await using var rig = await Open();
        var id = await rig.Running();
        await rig.Yield(id, builder.Current, "ready");
        var moved = await Accepted(rig, id, new("second"));
        await Rests(rig, id, moved.Seq);
        Assert.Equal(other.Describe().Resolve(null)!.Name, Assert.Single(other.Starts).Cast.Model);
    }

    [Fact]
    public async Task Only_the_effort_changes_and_the_model_and_its_account_stay()
    {
        await using var rig = await Open();
        var id = await rig.Running(cast: new(Rig.Provider, Ran, "high"));
        await rig.Yield(id, builder.Current, "drafted");
        var at = builder.Starts.Single().Cast;

        var moved = await Accepted(rig, id, at with { Effort = "low", Account = null });

        Assert.Equal((at, at with { Effort = "low" }), (To(moved, "from"), To(moved)));
        await rig.SayAndRun(id, "shorter", 2);
        Assert.Equal(at with { Effort = "low" }, builder.Starts.Last().Cast);
        Assert.Equal(["build", "drafted"], Told(builder.Starts.Last()));

        // Without an effort the model goes by its own.
        await rig.Yield(id, builder.Current, "shortened", rig.Record()[^1].Seq);
        await Accepted(rig, id, at with { Effort = null, Account = null });
        await rig.SayAndRun(id, "once more", 3);
        Assert.Equal(at with { Effort = null }, builder.Starts.Last().Cast);
    }

    [Fact]
    public async Task The_account_at_work_stays_though_another_has_less_to_do()
    {
        await using var rig = await Open();
        var id = await rig.Running(cast: new(Rig.Provider, Ran));
        await rig.Yield(id, builder.Current, "drafted");
        var at = builder.Starts.Single().Cast;
        await rig.Start("more of it", new(Rig.Provider, Account: at.Account), until: SessionState.Working);

        Assert.Contains("is the cast already working", await Refused(rig, id, at with { Account = null }));
        Assert.Equal(at with { Effort = "low" }, To(await Accepted(rig, id, at with { Effort = "low", Account = null })));
    }

    // What is named holds. What is not named is chosen as ever, except where an account is already bound.
    [Theory]
    [InlineData(null, null, "day", false)]
    [InlineData(null, "spare", "spare", true)]
    [InlineData("spare", null, "spare", true)]
    [InlineData("spare", "day", "day", true)]
    public async Task An_account_is_the_one_named_else_the_one_bound_else_the_one_at_work(string? bound, string? named, string expected, bool pinned)
    {
        await using var rig = await Open();
        var id = await rig.Running(cast: new(Rig.Provider, Account: bound));
        await rig.Yield(id, builder.Current, "drafted");

        var moved = await Accepted(rig, id, new(Rig.Provider, Asked, Account: named));

        Assert.Equal((expected, pinned), (To(moved).Account, Rig.Body(moved)["pinned"]!.GetValue<bool>()));
        await rig.SayAndRun(id, "go on", 2);
        Assert.Equal(new Cast(Rig.Provider, Asked, Account: expected), builder.Starts.Last().Cast);
    }

    [Fact]
    public async Task Back_on_the_roles_own_maker_the_account_the_role_is_bound_to_still_holds()
    {
        var settings = Accounts.Replace("\"provider\": \"scripted\"", """ "provider": "scripted", "account": "spare" """);
        await using var rig = await Open(settings);
        var id = await rig.Running();
        await rig.Yield(id, builder.Current, "drafted");
        await Rests(rig, id, (await Accepted(rig, id, new("second", Asked))).Seq);

        var back = await Accepted(rig, id, new(Rig.Provider, Asked));

        Assert.Equal("spare", To(back).Account);
    }

    [Fact]
    public async Task An_account_at_its_limit_gives_way_to_another_and_a_cut_turn_goes_on_at_once()
    {
        await using var rig = await Open(Next("""{"provider":"second"}""").Replace("\"defaults\": {", "\"defaults\": { \"onLimit\": [\"wait\"],"));
        var id = await rig.Running();
        Limit(builder, rig.Clock.Now.AddHours(1));
        await Decision(rig, id, Waiting);
        Assert.Equal("day", builder.Starts.Single().Cast.Account);

        var moved = await Accepted(rig, id, new(Rig.Provider, Ran));

        Assert.Equal("spare", To(moved).Account);
        Assert.Equal(Entry.Continue, (await rig.Input(id, 2, builder)).Kind);
    }

    [Theory]
    [InlineData("""{"provider":"fourth","model":"x"}""", "fourth/x has no driver here")]
    [InlineData("""{"provider":"second","model":"unheard"}""", "second/unheard is not a model its driver offers")]
    [InlineData("""{"provider":"second","model":"small"}""", "cannot hold the conversation")]
    [InlineData("""{"provider":"second","model":"model-asked","account":"off"}""", "no account ready")]
    [InlineData("""{"provider":"scripted","model":"model-that-ran"}""", "is the cast already working")]
    [InlineData("""{"effort":"low"}""", "names its provider")]
    public async Task A_cast_that_cannot_go_on_is_refused_with_why_and_the_conversation_goes_on(string target, string why)
    {
        // The role has somebody next, who is not asked in place of the one named.
        await using var rig = await Open(Next("""{"provider":"third"}"""));
        var id = await rig.Running(brief: string.Concat(Enumerable.Repeat("build it ", 20)));
        await rig.Yield(id, builder.Current, "done for now");

        var refused = await Refused(rig, id, JsonSerializer.Deserialize<Cast>(target, JsonSerializerOptions.Web)!);

        Assert.True(refused.Contains(why), refused);
        await rig.SayAndRun(id, "carry on", 2);
        Assert.Equal("carry on", builder.Turns.Last().Input.Text);
        Assert.Equal((0, 0), (other.Starts.Count, third.Starts.Count));
    }

    [Theory, ClassData(typeof(Both))]
    public async Task One_that_does_not_open_leaves_the_conversation_with_the_model_it_had_and_can_be_asked_again(bool resting)
    {
        var broken = true;
        var second = new Scripted("second", new TaskCompletionSource().Task, handsBack: false,
            opened: (_, _) => { if (broken) throw new InvalidOperationException("not signed in"); });
        await using var rig = await Rig.Open(Accounts, null, builder, second);
        var id = await rig.Running();
        if (resting) await rig.Yield(id, builder.Current, "drafted");
        else
        {
            builder.Current.Text("half of it");
            builder.Current.Report(Report.TurnEnded.ProviderFailure(1, "why"));
            await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        }

        var moved = await Accepted(rig, id, new("second", Asked, "low"));
        var back = await Decision(rig, id, Moved, moved.Seq);

        Assert.Equal((To(moved, "from"), "not signed in"), (To(back), Rig.Body(back)["back"]!.ToString()));
        if (resting) await Rests(rig, id, back.Seq);
        else
        {
            Assert.Equal(Entry.Continue, (await rig.Input(id, 2, builder)).Kind);
            await rig.Yield(id, builder.Current, "the rest", rig.Record()[^1].Seq);
        }
        broken = false;
        await Accepted(rig, id, new("second", Asked, "low"));
        await rig.SayAndRun(id, "go on", resting ? 2 : 3);
        Assert.Equal("go on", second.Turns.Single().Input.Text);
    }

    // A maker often tells only with the first turn that this account may not use the model.
    [Theory, ClassData(typeof(Both))]
    public async Task One_that_opens_and_dies_over_its_first_turn_gives_the_conversation_back_with_the_words_it_had(bool unsuited)
    {
        await using var rig = await Rig.Open(Accounts, new(Rig.Ending, Retries: 0), builder, other);
        var id = await rig.Running(cast: new(Rig.Provider, Account: "spare"));
        await rig.Yield(id, builder.Current, "drafted");
        var moved = await Accepted(rig, id, new("second", Asked));
        await Rests(rig, id, moved.Seq);
        await rig.SayAndRun(id, "the blue one", 2);

        other.Current.Report(new Report.RunEnded("no access to it", 1) { Unsuited = unsuited });

        var back = await Decision(rig, id, Moved, moved.Seq);
        Assert.Equal((To(moved, "from"), true), (To(back), Rig.Body(back)["pinned"]!.GetValue<bool>()));
        Assert.Contains("no access to it", Rig.Body(back)["back"]!.ToString());
        Assert.Equal(Entry.Continue, (await rig.Input(id, 3, builder)).Kind);
        Assert.Equal(["build", "drafted", "the blue one"], Told(builder.Starts.Last()));
        await rig.Yield(id, builder.Current, "blue it is", rig.Record()[^1].Seq);

        // One that has finished a turn is at work like any other, and stops like any other.
        await Accepted(rig, id, new("second", Asked));
        await rig.SayAndRun(id, "go on", 4);
        await rig.Yield(id, other.Current, "gone on", rig.Record()[^1].Seq);
        var after = (await rig.SayAndRun(id, "and on", 5)).Seq;
        other.Current.Report(new Report.RunEnded("crashed", 1));
        await rig.Until(Rig.Became(id, SessionState.Stopped), after);
    }

    [Fact]
    public async Task After_the_persons_own_interrupt_the_model_named_waits_for_their_words()
    {
        await using var rig = await Open();
        var id = await rig.Running();
        builder.Current.Text("half of it");
        Assert.Equal(CarriedOut, (await rig.Call(Interrupt, id)).Reply?.Message.Kind);
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));

        await Rests(rig, id, (await Accepted(rig, id, new("second", Asked))).Seq);

        await rig.SayAndRun(id, "the other half first", 2);
        Assert.Equal("the other half first", Assert.Single(other.Turns).Input.Text);
        Assert.Contains("half of it", Told(other.Starts.Single()));
    }

    [Fact]
    public async Task What_was_named_holds_after_parking_and_a_restart_and_the_roles_order_still_takes_over_by_itself()
    {
        await using var rig = await Open(Next("""{"provider":"second"}"""));
        var id = await rig.Running();
        await rig.Yield(id, builder.Current, "drafted");
        await Rests(rig, id, (await Accepted(rig, id, new("third", Asked, "low"))).Seq);
        await Park(rig, id);
        await using var again = await rig.Restart();

        await again.SayAndRun(id, "go on", 2);

        Assert.Equal([new Cast("third", Asked, "low"), new("third", Asked, "low")], third.Starts.Select(s => s.Cast));
        var after = again.Record()[^1].Seq;
        third.Current.Report(Report.TurnEnded.ProviderFailure(2, "overloaded", Outage.Passing));
        var passed = await Decision(again, id, Moved, after);
        Assert.Equal(("second", "night", "overloaded"), (To(passed).Provider, To(passed).Account, Rig.Body(passed)["failed"]!.ToString()));
        Assert.Equal(Entry.Continue, (await again.Input(id, 3, other)).Kind);
        Assert.Equal(["build", "drafted", "go on"], Told(other.Starts.Single()));
    }

    // Nothing here runs the maker the conversation was with any more. It is asked for nothing on the way out.
    [Theory, ClassData(typeof(Both))]
    public async Task A_conversation_whose_maker_is_gone_goes_on_with_another_before_and_after_it_stopped(bool stopped)
    {
        await using var rig = await Rig.Open(Accounts, null, builder, other);
        var id = await rig.Running();
        await rig.Yield(id, builder.Current, "drafted");
        await using var away = await rig.Restart(other);
        if (stopped)
        {
            await away.Call(Say, id, "the blue one");
            Assert.Contains("has no driver here", (await away.Until(Rig.Became(id, SessionState.Stopped)))[^1].Message.Body);
            // Nobody is next in its role, so only a name helps.
            Assert.Contains("it is stopped", (await away.Call(Move, id)).Reply!.Message.Text);
            Assert.Contains("fourth/x has no driver here", await Refused(away, id, new("fourth", "x")));
        }

        await Accepted(away, id, new("second", Asked));
        if (!stopped) await away.Call(Say, id, "the blue one");

        Assert.Equal("the blue one", (await away.Input(id, 2, other)).Text);
        Assert.Equal(["build", "drafted"], Told(other.Starts.Single()));
        Assert.Single(other.Turns);
    }

    [Fact]
    public async Task Where_neither_the_maker_that_is_gone_nor_the_one_named_opens_it_stops_again_with_the_words_kept_for_a_third()
    {
        var second = new Scripted("second", opened: (_, _) => throw new InvalidOperationException("not signed in"));
        await using var rig = await Rig.Open(new Rig.Recorded(), Accounts, null, [builder, second, third]);
        var id = await rig.Running();
        await rig.Yield(id, builder.Current, "drafted");
        await using var away = await rig.Restart(installed: [second, third]);
        await away.Call(Say, id, "the blue one");
        var stopped = (await away.Until(Rig.Became(id, SessionState.Stopped)))[^1].Seq;

        var back = await Decision(away, id, Moved, (await Accepted(away, id, new("second", Asked))).Seq);

        Assert.Equal((Rig.Provider, "not signed in"), (To(back).Provider, Rig.Body(back)["back"]!.ToString()));
        Assert.Contains("has no driver here", (await away.Until(m => m.Seq > stopped && Rig.Became(id, SessionState.Stopped)(m)))[^1].Message.Body);
        await Accepted(away, id, new("third", Asked));
        Assert.Equal("the blue one", (await away.Input(id, 2, third)).Text);
    }

    [Fact]
    public async Task While_the_maker_is_out_of_service_the_one_named_takes_the_cut_turn_up_without_waiting()
    {
        await using var rig = await Open();
        var id = await rig.Running(cast: new(Rig.Provider, Account: "day"));
        builder.Current.Text("half of it");
        builder.Current.Report(Report.TurnEnded.ProviderFailure(1, "overloaded", Outage.Passing));
        await rig.Until(Rig.Became(id, SessionState.Starting), after: (await rig.Until(Rig.Written(TurnEnded, id)))[^1].Seq - 1);

        await Accepted(rig, id, new("second", Asked));

        Assert.Equal(Entry.Continue, (await rig.Input(id, 2, other)).Kind);
        Assert.Contains("half of it", Told(other.Starts.Single()));
        await rig.Yield(id, other.Current, "the rest", rig.Record()[^1].Seq);
        // The pause that was running has nothing left to wake.
        rig.Clock.Now += TimeSpan.FromHours(1);
        await rig.SayAndRun(id, "go on", 3);
        Assert.Equal((1, 2), (builder.Turns.Count, other.Turns.Count));
    }

    [Fact]
    public async Task A_brief_no_account_was_free_for_goes_to_the_maker_named()
    {
        await using var rig = await Open(Off(Accounts, "spare"));
        var first = await rig.Running("first");
        Limit(builder, rig.Clock.Now.AddHours(1));
        await Decision(rig, first, Waiting);
        var (id, _) = await rig.Start("second brief", until: SessionState.WaitingOnPerson);

        var moved = await Accepted(rig, id, new("second", Asked));

        Assert.Equal((Rig.Provider, "second"), (To(moved, "from").Provider, To(moved).Provider));
        Assert.Equal("second brief", (await rig.Input(id, 1, other)).Text);
        Assert.Single(builder.Starts);
    }

    [Fact]
    public async Task A_conversation_the_person_stopped_opens_with_the_model_named_and_keeps_its_folder_from_others()
    {
        await using var rig = await Open();
        var id = await rig.Running();
        builder.Current.Text("half of it");
        await rig.Call(Stop, id);
        await rig.Until(Rig.Became(id, SessionState.Stopped));
        var folder = builder.Starts.Single().Folder;
        var (holder, _) = await rig.Start("another", new("third"), folder: folder, until: SessionState.Working);

        var held = (await rig.MoveTo(id, new("second", Asked))).Reply!.Message;
        Assert.Equal((RuntimeProtocol.Refused, Value.Of(holder)), (held.Kind, held.Attrs["holder"]));
        await rig.Call(Stop, holder);
        await rig.Until(Rig.Became(holder, SessionState.Stopped));

        await Rests(rig, id, (await Accepted(rig, id, new("second", Asked))).Seq);
        Assert.Empty(other.Turns);
        await rig.SayAndRun(id, "go on", 2);
        Assert.Contains("half of it", Told(other.Starts.Single()));
    }

    [Fact]
    public void A_named_cast_is_taken_where_a_resume_would_be_and_nowhere_a_hand_over_is_barred_otherwise()
    {
        var run = new SessionFact.RunOpened("s", 1, new("scripted"), null, Opening.Cold, Seeding.Native, [], 100, 0);
        var stopped = new Session("s") { State = SessionState.Stopped, Run = 1, Runs = [run] };
        Verb.Move named = new(new("second", Asked)), next = new();
        Assert.Equal((null, "it is stopped"), (Machine.Refusal(stopped, named), Machine.Refusal(stopped, next)));
        Assert.Equal("stopping ends the folder lease", Machine.Refusal(Rig.Fold(null!, new SessionFact.Requested("s", "builder", new(), "/w", "build", null) { Lease = "1" },
            new SessionFact.Became("s", SessionState.Stopped)), named));
        Assert.Equal("it is stopped", Machine.Refusal(stopped with { State = SessionState.Stopping }, named));
        // A session nobody holds any more hears a reason too.
        Assert.Equal("second/model-asked could not be asked; it stays as it was", Assert.IsType<Do.Refuse>(Assert.Single(Machine.On(stopped, named, named).Then)).Why);
        foreach (var state in new[] { SessionState.Done, SessionState.Failed, SessionState.Starting, SessionState.Working })
        {
            var s = stopped with { State = state, Turning = state == SessionState.Working };
            Assert.Equal(Machine.Refusal(s, next), Machine.Refusal(s, named));
            Assert.NotNull(Machine.Refusal(s, named));
        }
    }
}
