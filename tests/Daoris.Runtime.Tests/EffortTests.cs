using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Runtime.Tests.WaitFixture;

namespace Daoris.Runtime.Tests;

/// <summary>Another effort of the model at work is taken by the run that waits for the next words (note 199). A run that cannot change it opens again.</summary>
public sealed class EffortTests
{
    static readonly Cast High = new(Rig.Provider, "model-that-ran", "high", "day");
    static readonly Cast Low = High with { Effort = "low" };

    readonly Scripted builder = new(Rig.Provider, new TaskCompletionSource().Task, handsBack: false, resumes: true)
    {
        Adjusting = (_, _) => Task.FromResult(true),
    };
    readonly TaskCompletionSource<CancellationToken> asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The next change is held until the test answers it, or the runtime gives it up.</summary>
    TaskCompletionSource<bool> Hold()
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        builder.Adjusting = (_, ct) => { asked.TrySetResult(ct); return answer.Task; };
        return answer;
    }

    static async Task<string> Replied(Rig rig, Scripted driver, Cast? cast = null)
    {
        var id = await rig.Running(cast: cast ?? High with { Account = null });
        await rig.Yield(id, driver.Current, "drafted");
        return id;
    }

    static async Task<Stored> Accepted(Rig rig, string id, Cast to)
    {
        var after = rig.Record()[^1].Seq;
        var reply = (await rig.MoveTo(id, to)).Reply!.Message;
        Assert.True(reply.Kind == CarriedOut, reply.Text);
        return await Decision(rig, id, Moved, after);
    }

    static string Refused(Rig rig, string id, Answer answer)
    {
        Assert.Equal(RuntimeProtocol.Refused, answer.Reply!.Message.Kind);
        Assert.DoesNotContain(rig.Record(), Rig.Written(Moved, id).Invoke);
        return answer.Reply.Message.Text!;
    }

    static Cast Named(Stored moved, string end) => JsonSerializer.Deserialize<Cast>(Rig.Body(moved)[end]!, JsonSerializerOptions.Web)!;
    static bool InPlace(Stored moved) => Rig.Body(moved)["inPlace"]?.GetValue<bool>() == true;
    static string[] Told(RunStart start) => [.. start.Window.Where(e => e.Kind != Entry.Instructions).Select(e => e.Text)];

    [Fact]
    public async Task The_run_that_waits_takes_each_change_and_hears_only_the_next_words()
    {
        await using var rig = await Rig.Open(Accounts, null, builder);
        var id = await rig.Running(cast: High with { Account = null });
        // A turn at work is left alone, as with any other model.
        Assert.Contains("a turn of it is running", Refused(rig, id, await rig.MoveTo(id, Low)));
        Assert.Empty(builder.Efforts);
        await rig.Yield(id, builder.Current, "drafted");
        var rested = rig.Record()[^1].Seq;

        var low = await Accepted(rig, id, Low with { Account = null });
        await Accepted(rig, id, High with { Effort = "max", Account = null });
        var own = await Accepted(rig, id, High with { Effort = null, Account = null });

        Assert.Equal((High, Low, true, true), (Named(low, "from"), Named(low, "to"), InPlace(low), Rig.Body(low)["byPerson"]!.GetValue<bool>()));
        Assert.Equal((High with { Effort = "max" }, High with { Effort = null }), (Named(own, "from"), Named(own, "to")));
        await rig.SayAndRun(id, "shorter", 2);
        Assert.Equal(["low", "max", null], builder.Efforts);
        Assert.Single(builder.Starts);
        Assert.Equal(["build", "shorter"], builder.Turns.Select(t => t.Input.Text));
        // Nothing closed, opened or started for it.
        Assert.Equal([Moved, Moved, Moved, Entered, TurnStarted], rig.Record().Where(m => m.Seq > rested && m.Message.Subject == id
            && m.Message.Kind is Moved or Became or Opened or RunClosed or RunOpened or Entered or TurnStarted).Select(m => m.Message.Kind).Take(5));
        var view = Rig.Body((await rig.Call(Context, id)).Reply!);
        Assert.Equal(High with { Effort = null }, view["runs"]!.AsArray().Single()!["cast"].Deserialize<Cast>(JsonSerializerOptions.Web));
    }

    [Theory]
    [InlineData("low")]
    [InlineData(null)]
    public async Task What_it_took_holds_after_parking_and_a_restart_without_reading_the_conversation_again(string? effort)
    {
        await using var rig = await Rig.Open(Accounts, null, builder);
        var id = await Replied(rig, builder);
        await Accepted(rig, id, High with { Effort = effort });

        await Park(rig, id);
        await rig.SayAndRun(id, "go on", 2);
        var parked = builder.Starts.Last();
        Assert.Equal((2, High with { Effort = effort }, "mark", 0), (builder.Starts.Count, parked.Cast, parked.Mark, parked.Window.Length));

        await rig.Yield(id, builder.Current, "gone on", rig.Record()[^1].Seq);
        await using var again = await rig.Restart();
        await again.SayAndRun(id, "and on", 3);
        var restarted = builder.Starts.Last();
        Assert.Equal((3, High with { Effort = effort }, "mark"), (builder.Starts.Count, restarted.Cast, restarted.Mark));
    }

    // Its program can still go on from the thread it kept, told the effort by name. Left out, the thread would stay on the effort it had.
    [Theory]
    [InlineData("low", false)]
    [InlineData("low", true)]
    [InlineData(null, false)]
    public async Task One_that_cannot_change_it_opens_again_and_reads_the_conversation_only_where_it_has_to(string? effort, bool parked)
    {
        builder.Adjusting = null;
        await using var rig = await Rig.Open(Accounts, null, builder);
        var id = await Replied(rig, builder);
        if (parked) await Park(rig, id);

        var moved = await Accepted(rig, id, High with { Effort = effort });
        await rig.SayAndRun(id, "go on", 2);

        Assert.False(InPlace(moved));
        Assert.Equal(parked ? 0 : 1, builder.Efforts.Count);
        var start = builder.Starts.Last();
        Assert.Equal((2, High with { Effort = effort }, effort is null ? null : "mark"), (builder.Starts.Count, start.Cast, start.Mark));
        Assert.Equal(effort is null ? ["build", "drafted"] : [], Told(start));
        Assert.Equal("go on", builder.Turns.Last().Input.Text);
    }

    [Fact]
    public async Task A_refusal_says_why_and_leaves_the_run_and_its_effort_as_they_were()
    {
        await using var rig = await Rig.Open(Accounts, null, builder);
        var id = await Replied(rig, builder);
        builder.Adjusting = (_, _) => throw new InvalidOperationException("low is not offered to this account");

        var why = Refused(rig, id, await rig.MoveTo(id, Low));

        Assert.Contains("low is not offered to this account", why);
        await rig.SayAndRun(id, "go on", 2);
        Assert.Single(builder.Starts);
        builder.Adjusting = (_, _) => Task.FromResult(true);
        await rig.Yield(id, builder.Current, "gone on", rig.Record()[^1].Seq);
        Assert.Equal((High, Low), (await Accepted(rig, id, Low)) is var moved ? (Named(moved, "from"), Named(moved, "to")) : default);
    }

    // Whether it took the effort is unknown then. A fresh run is known to have the one on record.
    [Theory, ClassData(typeof(Both))]
    public async Task Where_no_clear_answer_comes_the_change_is_refused_and_the_next_words_open_the_run_as_recorded(bool silent)
    {
        await using var rig = await Rig.Open(Accounts, null, builder);
        var id = await Replied(rig, builder);
        Hold();
        if (!silent) builder.Adjusting = (_, _) => Task.FromException<bool>(new IOException("the pipe broke"));

        var press = rig.MoveTo(id, Low);
        if (silent)
        {
            var given = await asked.Task.WaitAsync(Patience.Token);
            await rig.Advance(Rig.Ending, press);
            Assert.NotNull((await press).Reply);
            Assert.True(given.IsCancellationRequested);
        }
        var why = Refused(rig, id, await press);

        if (!silent) Assert.Contains("the pipe broke", why);
        await rig.Until(Rig.Written(RunClosed, id));
        await rig.SayAndRun(id, "go on", 2);
        Assert.Equal((2, High, "mark"), (builder.Starts.Count, builder.Starts.Last().Cast, builder.Starts.Last().Mark));
        builder.Adjusting = (_, _) => Task.FromResult(true);
        await rig.Yield(id, builder.Current, "gone on", rig.Record()[^1].Seq);
        Assert.True(InPlace(await Accepted(rig, id, Low)));
    }

    [Fact]
    public async Task Words_sent_while_it_is_asked_follow_the_change()
    {
        await using var rig = await Rig.Open(Accounts, null, builder);
        var id = await Replied(rig, builder);
        var answer = Hold();

        var press = rig.MoveTo(id, Low);
        await asked.Task.WaitAsync(Patience.Token);
        var said = rig.Call(Say, id, "shorter");
        Assert.Single(builder.Turns);
        answer.SetResult(true);

        Assert.Equal((CarriedOut, CarriedOut), ((await press).Reply!.Message.Kind, (await said).Reply!.Message.Kind));
        Assert.Equal("shorter", (await rig.Input(id, 2, builder)).Text);
        Assert.Single(builder.Starts);
    }

    // The press is long given up by then, but the program works with the effort it took, so that is what has to be on record.
    [Fact]
    public async Task A_change_taken_after_the_machine_slept_is_on_record_though_its_press_is_over()
    {
        await using var rig = await Rig.Open(Accounts, new(Rig.Ending) { Park = FakeClock.Lease * 3 }, builder);
        var id = await Replied(rig, builder);
        var answer = Hold();

        var press = rig.MoveTo(id, Low);
        await asked.Task.WaitAsync(Patience.Token);
        await rig.SleepUntil(rig.Clock.Now + FakeClock.Lease);
        Assert.Null((await press).Reply);
        answer.SetResult(true);

        var moved = await Decision(rig, id, Moved);
        Assert.Equal((Low, true), (Named(moved, "to"), InPlace(moved)));
        await rig.SayAndRun(id, "go on", 2);
        Assert.Single(builder.Starts);
    }

    [Fact]
    public async Task A_stop_does_not_wait_for_the_answer()
    {
        await using var rig = await Rig.Open(Accounts, null, builder);
        var id = await Replied(rig, builder);
        Hold();

        var press = rig.MoveTo(id, Low);
        var given = await asked.Task.WaitAsync(Patience.Token);
        Assert.Equal(CarriedOut, (await rig.Call(Stop, id)).Reply?.Message.Kind);

        Refused(rig, id, await press);
        Assert.True(given.IsCancellationRequested);
        await rig.Until(Rig.Became(id, SessionState.Stopped));
        await rig.Call(Resume, id);
        await rig.SayAndRun(id, "go on", 2);
        Assert.Equal(High, builder.Starts.Last().Cast);
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("outage")]
    [InlineData("interrupted")]
    public async Task A_cut_turn_goes_on_at_once_in_the_same_run_unless_the_person_cut_it(string end)
    {
        await using var rig = await Rig.Open(Accounts, null, builder);
        var id = await rig.Running(cast: High);
        builder.Current.Text("half of it");
        if (end == "interrupted") await rig.Call(Interrupt, id);
        else builder.Current.End("providerFailed", "overloaded", end == "outage" ? Outage.Passing : null);
        var ended = (await rig.Until(Rig.Written(TurnEnded, id)))[^1].Seq;
        await rig.Until(Rig.Became(id, end == "outage" ? SessionState.Starting : SessionState.WaitingOnPerson), ended - 1);

        Assert.True(InPlace(await Accepted(rig, id, Low)));

        if (end == "interrupted") await rig.Call(Say, id, "the other half");
        Assert.Equal(end == "interrupted" ? Entry.Message : Entry.Continue, (await rig.Input(id, 2, builder)).Kind);
        // The pause of an outage has nothing left to wake.
        rig.Clock.Now += TimeSpan.FromHours(1);
        await rig.Yield(id, builder.Current, "the rest", rig.Record()[^1].Seq);
        Assert.Equal((1, 2), (builder.Starts.Count, builder.Turns.Count));
    }

    [Theory]
    [InlineData("model-asked", "day")]
    [InlineData("model-that-ran", "spare")]
    public async Task Another_model_or_account_is_opened_and_the_run_is_not_asked(string model, string account)
    {
        await using var rig = await Rig.Open(Accounts, null, builder);
        var id = await Replied(rig, builder, High);
        var to = new Cast(Rig.Provider, model, "low", account);

        Assert.False(InPlace(await Accepted(rig, id, to)));
        await rig.SayAndRun(id, "go on", 2);

        Assert.Empty(builder.Efforts);
        Assert.Equal((to, null), (builder.Starts.Last().Cast, builder.Starts.Last().Mark));
        Assert.Equal(["build", "drafted"], Told(builder.Starts.Last()));
    }

    [Fact]
    public async Task Somebody_else_signed_in_on_the_account_opens_it_again_and_one_read_only_later_does_not()
    {
        var reports = new Queue<AccountReport>();
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, handsBack: false)
        {
            Accounts = new("WORK_HOME", (_, _, _, _) => Task.FromResult(reports.Dequeue())), Adjusting = (_, _) => Task.FromResult(true),
        };
        async Task Read(Rig on, string who)
        {
            reports.Enqueue(new(AccountPhase.SignedIn, who) { Catalog = [new(High.Model!, null)] });
            await on.ReadAccount("day");
        }
        await using var rig = await Rig.Open(Accounts, null, driver);
        await Read(rig, "me");
        var id = await Replied(rig, driver, High);
        await Read(rig, "you");
        Assert.False(InPlace(await Accepted(rig, id, Low)));

        // After a start nobody has read the account by the time its run opens.
        await using var again = await rig.Restart(quit: true);
        await again.SayAndRun(id, "go on", 2);
        await again.Yield(id, driver.Current, "gone on", again.Record()[^1].Seq);
        await Read(again, "you");
        Assert.True(InPlace(await Accepted(again, id, High)));
    }

    [Fact]
    public async Task A_run_that_dies_over_its_first_turn_after_two_changes_goes_back_to_the_effort_that_last_worked()
    {
        await using var rig = await Rig.Open(Accounts, new(Rig.Ending, Retries: 0), builder);
        var id = await Replied(rig, builder);
        await Accepted(rig, id, Low);
        var last = await Accepted(rig, id, High with { Effort = "max" });
        await rig.SayAndRun(id, "go on", 2);

        builder.Current.Report(new Report.RunEnded("cannot think that hard", 1));

        var back = await Decision(rig, id, Moved, last.Seq);
        Assert.Equal((High with { Effort = "max" }, High), (Named(back, "from"), Named(back, "to")));
        Assert.Contains("cannot think that hard", Rig.Body(back)["back"]!.ToString());
        Assert.Equal(Entry.Continue, (await rig.Input(id, 3, builder)).Kind);
        // What its program kept may be what it died of, so this one reads the conversation.
        Assert.Equal((High, null), (builder.Starts.Last().Cast, builder.Starts.Last().Mark));
        Assert.Equal(["build", "drafted", "go on"], Told(builder.Starts.Last()));
    }

    [Fact]
    public void The_run_keeps_what_was_counted_and_only_its_effort_is_not_told_yet()
    {
        var run = new SessionFact.RunOpened("s", 1, High, "mark", Opening.Cold, Seeding.Native, [new(1, 1)], 100, 1) { Seeded = true, Expects = new(High.Model, "high") };
        var ran = new Report.Ran(1, Rig.Provider, null, High.Model, "high");
        var session = Rig.Fold(new Session("s") { State = SessionState.WaitingOnPerson, Entries = [new(1, Entry.Brief, "build")], Waiting = [1] }, run,
            new SessionFact.TurnStarted("s", 1, 1, 1), new SessionFact.TurnRan("s", 1, 1, ran),
            new SessionFact.Filled("s", 1, new(1, 40, 100, High.Model!)), new SessionFact.TurnEnded("s", 1, 1, ran, "yielded"));
        var move = new SessionFact.Moved("s", High, Low, LimitStep.Agent, true, []) { ByPerson = true, InPlace = true };

        var after = Rig.Fold(session, move);

        Assert.Equal((session.State, true, 1, session.Covered), (after.State, after.Resident, after.Run, after.Covered));
        Assert.Equal((40, new Tier(High.Model, null)), (after.Live!.Tokens, after.Readings.RanFor(Low)));
        var now = Assert.Single(after.Runs);
        Assert.Equal((Low, true, new Tier(High.Model, "low"), Low), (now.Cast, now.Pinned, now.Expects, after.Asked));
        Assert.Equal((null, High), (after.Limits.Moving, after.Limits.Unproven?.From));
        // Back where it was, there is nothing left to prove.
        Assert.Null(Rig.Fold(after, move with { From = Low, To = High }).Limits.Unproven);
    }
}
