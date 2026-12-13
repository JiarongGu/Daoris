using System.Text;
using Daoris.Hal;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.RuntimeService;

namespace Daoris.Runtime.Tests;

public sealed class ActTests
{
    [Theory]
    [InlineData("allow")]
    [InlineData("ask")]
    public async Task An_act_of_the_providers_own_is_published_by_the_sessions_consumer_and_runs_on_allow_or_release(string cell)
    {
        var driver = new Scripted(Rig.Provider, handsBack: false, acts: [ActClass.Run]);
        await using var rig = await Rig.Open(Rig.Machine(doors: (ActClass.Run, cell)), drivers: driver);
        var (id, _) = await rig.Start("build it");
        if (cell == "ask")
        {
            var asked = await rig.Asked();
            Assert.Equal(Own(ActClass.Run), Rig.Body(asked.Message)["kind"]!.GetValue<string>());
            await rig.Answer(asked, "once");
        }

        var read = await rig.Until(Rig.Written(ActOutcome, id));

        var (intent, outcome) = (read.Single(Rig.Written(ActIntent, id)), Rig.Body(read[^1]));
        var published = rig.Record().Single(Rig.Written(Own(ActClass.Run), id));
        Assert.Equal(("run", "decided"), (Rig.Body(intent)["class"]!.GetValue<string>(), Rig.Body(intent)["caught"]!.GetValue<string>()));
        Assert.Equal((Rig.Body(read.Single(Rig.Written(Opened, id)))["consumer"]!.GetValue<long>(), (long?)intent.Seq), (published.From!.Value, published.Message.Re));
        Assert.Single(driver.Happened);
        Assert.Equal(("done", Scripted.Output), (outcome["end"]!.GetValue<string>(), outcome["result"]!["text"]!.GetValue<string>()));
    }

    [Fact]
    public async Task An_interrupt_cuts_off_its_own_act_before_an_answer_even_when_the_next_turn_reuses_the_id()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false, acts: [ActClass.Run]);
        await using var rig = await Rig.Open(Rig.Machine(doors: (ActClass.Run, "ask")), drivers: driver);
        var (id, _) = await rig.Start("build it");
        var first = await rig.Asked();
        await rig.Call(Interrupt, id);
        await rig.Call(Say, id, "go on");
        var next = await rig.Until(m => Rig.Written(ActIntent, id)(m) && m.Seq > first.Message.Seq);
        Assert.Equal(1, Rig.Body(next.Single(Rig.Written(ActCutOff, id)))["act"]!["turn"]!.GetValue<int>());

        await rig.Answer(first, "once");

        await rig.Answer(await rig.Asked(first.Message.Seq), "once");
        var done = (await rig.Until(Rig.Written(ActOutcome, id)))[^1];
        Assert.Equal(2, Rig.Body(done)["act"]!["turn"]!.GetValue<int>());
        Assert.Equal(2, Assert.Single(driver.Happened).Turn);
    }

    [Fact]
    public async Task Done_after_a_denial_breaks_the_card_and_leaves_the_refusal_as_the_only_outcome()
    {
        var driver = new Scripted(Rig.Provider, breaks: Scripted.Defies, acts: [ActClass.Run]);
        await using var rig = await Rig.Open(Rig.Machine(doors: (ActClass.Run, "false")), drivers: driver);
        var (id, _) = await rig.Start("build it");

        var read = await rig.Until(Rig.Written(Closed, id));

        Assert.Contains("card", Rig.Body(read[^1])["failed"]!.GetValue<string>());
        Assert.Equal("refused", Rig.Body(read.Single(Rig.Written(ActOutcome, id)))["end"]!.GetValue<string>());
    }

    [Fact]
    public async Task An_act_the_card_only_sees_is_written_marked_seen_with_its_outcome_and_is_never_put_to_the_gate()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false, acts: [ActClass.Other]);
        await using var rig = await Rig.Open(drivers: driver);
        var (id, _) = await rig.Start("build it");

        var read = await rig.Until(Rig.Written(ActOutcome, id));

        Assert.Equal("seen", Rig.Body(read.Single(Rig.Written(ActIntent, id)))["caught"]!.GetValue<string>());
        Assert.Equal(Scripted.Output, Rig.Body(read[^1])["result"]!["text"]!.GetValue<string>());
        Assert.Single(driver.Happened);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == Own(ActClass.Other));
    }

    [Fact]
    public async Task A_result_longer_than_the_policy_holds_whole_is_kept_in_a_file_and_its_entry_holds_its_head_and_where_it_is_kept()
    {
        const string whole = "a result longer than its entry holds";
        await using var rig = await Rig.Open(new Policy(4, Rig.Ending, Whole: 8), new Scripted(Rig.Provider, handsBack: false, acts: [ActClass.Run], output: whole));
        var (id, _) = await rig.Start("build it");

        var read = await rig.Until(Rig.Written(ActOutcome, id));
        var result = Rig.Body(read[^1])["result"]!;

        Assert.Equal(whole[..8], result["text"]!.GetValue<string>());
        Assert.Equal($"{Results}/{id}/{read.Single(Rig.Written(ActIntent, id)).Seq}.txt", result["kept"]!.GetValue<string>());
        Assert.Equal(whole, Encoding.UTF8.GetString((await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / result["kept"]!.GetValue<string>()))!));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_door_finishes_after_the_run_dies_and_its_outcome_lands_before_release_even_if_the_file_write_fails(bool stopping, bool blocked)
    {
        IRunSink? run = null;
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, Scripted.Deaf, opened: (_, sink) => run = sink);
        await using var rig = await Rig.Open(new Policy(1, Rig.Ending, Whole: 5, Retries: 0), driver);
        await rig.Window.DeclareAndJoinAsync("build", [Act("build")], 1, FakeClock.Lease);
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Written(TurnStarted, id));
        run!.Report(new Report.ActProposed(new(1, 1, "a"), ActClass.Door, "build", "build it"));
        var door = await rig.Asked(kind: Act("build"));
        var stop = stopping ? rig.Call(Stop, id) : null;
        if (stopping) await driver.Interrupted.WaitAsync(Patience.Token);

        run.Report(new Report.RunEnded("died"));

        await rig.Until(Rig.Written(RunClosed, id));
        var (second, _) = await rig.Start("next");
        await rig.Until(Rig.Written(TurnStarted, second));
        Assert.True(driver.Turns.First().Token.IsCancellationRequested);
        if (stop is not null) Assert.Equal(CarriedOut, (await stop).Reply?.Message.Kind);
        if (blocked) await rig.Files.CreateFolderAsync(FilePath.Parse(Rig.Home) / Results / id / $"{door.Message.Message.Re}.txt");
        var reply = await rig.Window.Acknowledge(door.Receipt, new Message(Done, id) { Text = blocked ? "built in full" : "built" });
        Assert.Equal(Verdict.Admitted, reply.Verdict);
        var released = await rig.Until(m => m.Message.Kind == Kinds.ConsumerEnded || stopping && Rig.Written(Closed, id)(m));
        Assert.Equal(Kinds.ConsumerEnded, released[^1].Message.Kind);
        Assert.DoesNotContain(released, Rig.Written(ActCutOff, id).Invoke);
        var outcome = released.Single(Rig.Written(ActOutcome, id));
        var result = Rig.Body(outcome)["result"]!;
        Assert.Equal((door.Message.Seq, "built"), (outcome.Message.Re, result["text"]!.GetValue<string>()));
        if (blocked) Assert.Contains("is a folder", result["notKept"]!.GetValue<string>());
    }

    [Fact]
    public async Task Runtime_shutdown_settles_the_held_act_once_as_the_run_closes()
    {
        await using var rig = await Rig.Open(Rig.Machine(doors: (ActClass.Run, "ask")), drivers: new Scripted(Rig.Provider, acts: [ActClass.Run]));
        var (id, _) = await rig.Start("build it");
        await rig.Asked();

        await rig.Stop();

        Assert.Equal([TurnEnded, RunClosed, ActCutOff], rig.Record().Where(m => m.Message.Subject == id && m.Message.Kind is TurnEnded or RunClosed or ActCutOff or ActOutcome)
            .Select(m => m.Message.Kind));
    }

    [Fact]
    public async Task A_stop_reaches_a_session_whose_act_waits_on_the_person_and_the_act_is_cut_off_without_happening()
    {
        var driver = new Scripted(Rig.Provider, acts: [ActClass.Run]);
        await using var rig = await Rig.Open(Rig.Machine(doors: (ActClass.Run, "ask")), drivers: driver);
        var (id, _) = await rig.Start("build it");
        await rig.Asked();

        var answer = await rig.Call(Stop, id);

        var record = rig.Record();
        var cut = record.Single(Rig.Written(ActCutOff, id));
        var act = Rig.Body(record.Single(Rig.Written(ActIntent, id)))["act"]!;
        Assert.Equal((CarriedOut, act.ToJsonString(), Entry.CutOff),
            (answer.Reply?.Message.Kind, Rig.Body(cut)["act"]!.ToJsonString(), Rig.Body(cut)["note"]!["kind"]!.GetValue<string>()));
        Assert.True(cut.Seq < record.Single(Rig.Written(RunClosed, id)).Seq && cut.Seq < answer.Reply!.Seq);
        Assert.Empty(driver.Happened);
    }

    public static TheoryData<ActClass> Decided => new(new Scripted(Rig.Provider).Describe().Catches.Where(c => c.Value == Catch.Decided).Select(c => c.Key));

    /// <summary>The card's truth (note 41's contract suite), for the scripted driver.</summary>
    [Theory]
    [MemberData(nameof(Decided))]
    public async Task For_each_class_the_card_calls_decided_an_act_the_gate_refuses_does_not_happen(ActClass of)
    {
        var driver = new Scripted(Rig.Provider, handsBack: false, acts: [of]);
        await using var rig = await Rig.Open(Rig.Machine(doors: (of, "false")), drivers: driver);
        var (id, _) = await rig.Start("build it");

        var read = await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));

        var outcome = Rig.Body(read.Single(Rig.Written(ActOutcome, id)));
        Assert.Equal("refused", outcome["end"]!.GetValue<string>());
        Assert.Contains("denied by rule", outcome["result"]!["text"]!.GetValue<string>());
        Assert.Empty(driver.Happened);
    }
}
