using System.Text;
using Daoris.Hal;
using static Daoris.Runtime.Protocol.RuntimeProtocol;
using static Daoris.Runtime.RuntimeService;

namespace Daoris.Runtime.Tests;

public sealed class ActTests
{
    // The opened attempt records whether the role it runs as may take a reader's fix back once, as its settings resolved for this
    // attempt, so Work reads the grant of the session that actually ran, never a later edit.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_opened_attempt_carries_the_reviseOnce_its_role_resolved(bool allowed)
    {
        var machine = Rig.Machine().Replace("\"builder\":{}", allowed ? "\"builder\":{\"reviseOnce\":true}" : "\"builder\":{}");
        await using var rig = await Rig.Open(machine, drivers: new Scripted(Rig.Provider));
        var (id, _) = await rig.Start("build it");
        var opened = Rig.Body((await rig.Until(Rig.Written(Opened, id)))[^1]);
        Assert.Equal(allowed, opened["reviseOnce"]?.GetValue<bool>() == true);
    }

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

    [Theory, ClassData(typeof(Both))]
    public async Task A_denied_act_keeps_the_reason_and_reporting_it_done_breaks_the_card(bool defies)
    {
        var driver = new Scripted(Rig.Provider, breaks: defies ? Scripted.Defies : null, handsBack: false, acts: [ActClass.Run]);
        await using var rig = await Rig.Open(Rig.Machine(doors: (ActClass.Run, "false")), new(Rig.Ending, Whole: defies ? 5 : Policy.WholeResult), driver);
        var (id, _) = await rig.Start("build it");
        var read = await rig.Until(Rig.Became(id, defies ? SessionState.Failed : SessionState.WaitingOnPerson));
        var outcome = Rig.Body(read.Single(Rig.Written(ActOutcome, id)));
        Assert.Equal("refused", outcome["end"]!.GetValue<string>());
        if (defies) Assert.Contains("card", Rig.Body(read.Single(Rig.Written(Closed, id)))["failed"]!.GetValue<string>());
        else Assert.Contains("denied by rule", outcome["result"]!["text"]!.GetValue<string>());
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
    public async Task A_refused_outcome_removes_the_whole_result_it_staged()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false, acts: [ActClass.Run]);
        await using var rig = await Rig.Open(new Rig.Recorded { Deny = ActOutcome }, Rig.Machine(), new(Rig.Ending, Whole: 1), [driver]);
        var (id, _) = await rig.Start("build");
        var record = await rig.Until(Rig.Became(id, SessionState.Failed));
        var intent = record.Single(Rig.Written(ActIntent, id));
        Assert.Null(await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / Results / id / $"{intent.Seq}.txt"));
    }

    [Fact]
    public async Task A_result_longer_than_the_policy_holds_whole_is_kept_in_a_file_and_its_entry_holds_its_head_and_where_it_is_kept()
    {
        const string whole = "a result longer than its entry holds";
        await using var rig = await Rig.Open(new Policy(Rig.Ending, Whole: 8), new Scripted(Rig.Provider, handsBack: false, acts: [ActClass.Run], output: whole));
        var (id, _) = await rig.Start("build it");

        var read = await rig.Until(Rig.Written(ActOutcome, id));
        var result = Rig.Body(read[^1])["result"]!;

        Assert.Equal(whole[..8], result["text"]!.GetValue<string>());
        Assert.False(string.IsNullOrEmpty(result["blob"]?.GetValue<string>()));
        Assert.Equal($"{Results}/{id}/{read.Single(Rig.Written(ActIntent, id)).Seq}.txt", result["kept"]!.GetValue<string>());
        Assert.Equal(whole, Encoding.UTF8.GetString((await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / result["kept"]!.GetValue<string>()))!));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task A_door_finishes_after_the_run_dies_and_its_outcome_lands_before_release_even_if_the_file_write_fails(bool stopping, bool blocked)
    {
        var driver = new Scripted(Rig.Provider, new TaskCompletionSource().Task, Scripted.Deaf);
        await using var rig = await Rig.Open(new Policy(Rig.Ending, Whole: 5, Retries: 0), driver);
        var (id, _) = await rig.Start("build it");
        var door = await rig.Build(driver, id);
        var stop = stopping ? rig.Call(Stop, id) : null;
        if (stopping) await driver.Interrupted.WaitAsync(Patience.Token);

        driver.Current.Report(new Report.RunEnded("died", 1));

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
    public async Task Stop_cuts_off_a_held_act_once_without_running_it()
    {
        var driver = new Scripted(Rig.Provider, acts: [ActClass.Run]);
        await using var rig = await Rig.Open(Rig.Machine(doors: (ActClass.Run, "ask")), drivers: driver);
        var (id, _) = await rig.Start("build it");
        await rig.Asked();
        Assert.Equal(CarriedOut, (await rig.Call(Stop, id)).Reply?.Message.Kind);

        var record = rig.Record();
        var cut = record.Single(Rig.Written(ActCutOff, id));
        var act = Rig.Body(record.Single(Rig.Written(ActIntent, id)))["act"]!;
        Assert.Equal(act.ToJsonString(), Rig.Body(cut)["act"]!.ToJsonString());
        Assert.Equal(Entry.CutOff, Rig.Body(cut)["note"]!["kind"]!.GetValue<string>());
        string[] expected = [TurnEnded, ActCutOff, RunClosed, CarriedOut];
        Assert.Equal(expected, record.Where(m => m.Message.Subject == id && m.Message.Kind is TurnEnded or RunClosed or ActCutOff or ActOutcome or CarriedOut)
            .Select(m => m.Message.Kind));
        Assert.Empty(driver.Happened);
    }
}
