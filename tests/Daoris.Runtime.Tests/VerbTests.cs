using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.RuntimeService;

namespace Daoris.Runtime.Tests;

public sealed class VerbTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_message_said_is_an_entry_given_to_the_running_turn_where_the_card_takes_one_and_otherwise_the_next_turns_input(bool midTurn)
    {
        var hold = new TaskCompletionSource();
        var driver = new Scripted(Rig.Provider, hold.Task, handsBack: false, midTurn: midTurn);
        await using var rig = await Rig.Open(drivers: driver);
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Written(TurnStarted, id));

        var answer = await rig.Call(Say, id, "and test it");
        hold.SetResult();

        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        var said = rig.Record().Single(m => Rig.Written(Entered, id)(m) && Rig.Body(m)["entry"]!["kind"]!.GetValue<string>() == Entry.Message);
        Assert.Equal((CarriedOut, true), (answer.Reply?.Message.Kind, said.Seq < answer.Reply!.Seq));
        string[] inputs = midTurn ? ["build it"] : ["build it", "and test it"], heard = midTurn ? ["and test it"] : [];
        Assert.Equal(inputs, driver.Inputs.Select(e => e.Text));
        Assert.Equal(heard, driver.Heard.Select(e => e.Text));
    }

    [Fact]
    public async Task An_interrupt_ends_the_running_turn_and_keeps_the_run_whose_next_turn_a_message_starts()
    {
        await using var rig = await Rig.Open(drivers: new Scripted(Rig.Provider, new TaskCompletionSource().Task, handsBack: false));
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Written(TurnStarted, id));

        var answer = await rig.Call(Interrupt, id);
        await rig.Call(Say, id, "go on");

        var read = await rig.Until(m => Rig.Written(TurnStarted, id)(m) && Rig.Body(m)["turn"]!.GetValue<int>() == 2);
        var ended = read.Single(Rig.Written(TurnEnded, id));
        Assert.Equal((CarriedOut, "interrupted", true), (answer.Reply?.Message.Kind, Rig.Body(ended)["reason"]!.GetValue<string>(), ended.Seq < answer.Reply!.Seq));
        Assert.Equal((SessionState.WaitingOnPerson, 1), (Rig.StateOf(read.Last(Rig.Written(Became, id))), Rig.Body(read[^1])["run"]!.GetValue<int>()));
        Assert.DoesNotContain(read, Rig.Written(RunClosed, id).Invoke);
    }

    [Fact]
    public async Task A_stop_ends_the_running_turn_closes_the_run_and_releases_the_attempt_before_it_is_answered()
    {
        await using var rig = await Rig.Open(drivers: new Scripted(Rig.Provider, new TaskCompletionSource().Task));
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Written(TurnStarted, id));

        var answer = await rig.Call(Stop, id);

        var record = rig.Record();
        Assert.Equal(CarriedOut, answer.Reply?.Message.Kind);
        Stored[] order = [record.Single(Rig.Written(TurnEnded, id)), record.Single(Rig.Written(RunClosed, id)),
            record.Single(m => m.Message.Kind == ConfigurationService.Released), answer.Reply!];
        Assert.Equal(order.Select(m => m.Seq).Order(), order.Select(m => m.Seq));
        Assert.Contains(record, Rig.Became(id, SessionState.Stopped).Invoke);
    }

    [Fact]
    public async Task A_stop_whose_turn_does_not_end_closes_the_run_itself_once_the_policys_span_has_passed()
    {
        var deaf = new Scripted(Rig.Provider, new TaskCompletionSource().Task, Scripted.Deaf);
        await using var rig = await Rig.Open(drivers: deaf);
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Written(TurnStarted, id));
        var stopping = rig.Call(Stop, id);
        await deaf.Interrupted.WaitAsync(Patience.Token);

        await rig.Clock.UntilWaiting(rig.Clock.Now + Rig.Ending, Patience.Token);
        rig.Clock.Now += Rig.Ending;

        var answer = await stopping;
        var record = rig.Record();
        var ended = record.Single(Rig.Written(TurnEnded, id));
        Stored[] order = [ended, record.Single(Rig.Written(RunClosed, id)), record.Single(m => m.Message.Kind == ConfigurationService.Released), answer.Reply!];
        Assert.Equal((CarriedOut, "interrupted"), (answer.Reply?.Message.Kind, Rig.Body(ended)["reason"]!.GetValue<string>()));
        Assert.Equal(order.Select(m => m.Seq).Order(), order.Select(m => m.Seq));
    }

    [Fact]
    public async Task A_verb_held_past_its_lease_keeps_its_take_renewed()
    {
        var deaf = new Scripted(Rig.Provider, new TaskCompletionSource().Task, Scripted.Deaf);
        await using var rig = await Rig.Open(drivers: deaf);
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Written(TurnStarted, id));
        _ = rig.Call(Interrupt, id);
        await deaf.Interrupted.WaitAsync(Patience.Token);

        for (var i = 0; i < 3; i++)   // a lease and a half, half at a time, what fell due decided by the kernel before the next
        {
            rig.Clock.Now += FakeClock.Lease / 2;
            await rig.Tick();
        }

        var asked = rig.Record().Last(m => m.Message.Kind == Interrupt).Seq;
        Assert.DoesNotContain(rig.Decisions, d => d.Seq == asked && d.Outcome == "interrupted");
    }

    [Fact]
    public async Task A_say_whose_call_throws_is_answered_and_its_session_fails()
    {
        await using var rig = await Rig.Open(drivers: new Scripted(Rig.Provider, new TaskCompletionSource().Task, Scripted.SayThrows, midTurn: true));
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Written(TurnStarted, id));

        var answer = await rig.Call(Say, id, "and test it");

        Assert.NotNull(answer.Reply);
        Assert.Contains(Scripted.Fell, Rig.Body((await rig.Until(Rig.Became(id, SessionState.Failed)))[^1])["why"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_report_from_a_run_already_closed_is_passed_by()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false);
        await using var rig = await Rig.Open(drivers: driver);
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        await rig.Call(Stop, id);
        var resumed = await rig.Call(Resume, id);
        await rig.Until(m => Rig.Became(id, SessionState.WaitingOnPerson)(m) && m.Seq > resumed.Reply!.Seq);

        driver.Sinks.First().Report(new Report.TurnEnded("late"));
        await rig.Call(Say, id, "go on");

        var read = await rig.Until(m => Rig.Written(TurnStarted, id)(m) && Rig.Body(m)["turn"]!.GetValue<int>() == 2);
        Assert.DoesNotContain(read, m => Rig.Written(TurnEnded, id)(m) && Rig.Body(m)["reason"]!.GetValue<string>() == "late");
    }

    [Fact]
    public async Task A_verb_held_while_it_is_carried_out_holds_up_no_other_sessions_request()
    {
        var (deaf, hold) = (new Scripted("deaf", new TaskCompletionSource().Task, Scripted.Deaf), new TaskCompletionSource());
        await using var rig = await Rig.Open(null, deaf, new Scripted(Rig.Provider, hold.Task));
        var (first, _) = await rig.Start("first", new Cast("deaf"));
        await rig.Until(Rig.Written(TurnStarted, first));
        var (second, _) = await rig.Start("second");
        await rig.Until(Rig.Written(TurnStarted, second));
        var interrupting = rig.Call(Interrupt, first);
        await deaf.Interrupted.WaitAsync(Patience.Token);

        hold.SetResult();

        await rig.Until(Rig.Written(Closed, second));
        Assert.False(interrupting.IsCompleted);
    }

    [Fact]
    public async Task A_resume_prepares_the_next_attempt_and_opens_a_run_from_the_entries_kept_then_waits_on_the_person()
    {
        var driver = new Scripted(Rig.Provider, handsBack: false);
        await using var rig = await Rig.Open(drivers: driver);
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));
        await rig.Call(Stop, id);

        var answer = await rig.Call(Resume, id);

        Assert.Equal(CarriedOut, answer.Reply?.Message.Kind);
        var read = await rig.Until(m => Rig.Became(id, SessionState.WaitingOnPerson)(m) && m.Seq > answer.Reply!.Seq);
        Assert.Equal([Value.Of(1), Value.Of(2)], rig.Record().Where(m => m.Message.Kind == ConfigurationService.Prepare).Select(m => m.Message.Attrs["attempt"]));
        Assert.Equal(2, Rig.Body(read.Last(Rig.Written(Opened, id)))["attempt"]!.GetValue<int>());
        Assert.Equal(read.Where(Rig.Written(Entered, id)).Select(m => Rig.Body(m)["entry"]!["n"]!.GetValue<int>()), driver.Opened.Last().Window.Select(e => e.N));
        Assert.Single(read, Rig.Written(TurnStarted, id).Invoke);
    }

    [Fact]
    public async Task The_feed_tells_each_change_of_a_sessions_state_in_its_order_queued_where_no_run_may_open_yet()
    {
        var hold = new TaskCompletionSource();
        await using var rig = await Rig.Open(new Policy(1, Rig.Ending), new Scripted("held", hold.Task), new Scripted(Rig.Provider));
        var (first, _) = await rig.Start("first", new Cast("held"));
        await rig.Until(Rig.Written(TurnStarted, first));
        var (second, _) = await rig.Start("second");
        await rig.Until(Rig.Became(second, SessionState.Queued));

        hold.SetResult();

        var read = await rig.Until(Rig.Became(second, SessionState.Done));
        Assert.Equal([SessionState.Starting, SessionState.Queued, SessionState.Starting, SessionState.Working, SessionState.Acting, SessionState.Working,
            SessionState.Done], read.Where(Rig.Written(Became, second)).Select(Rig.StateOf));
    }

    [Fact]
    public async Task A_queued_session_stopped_leaves_the_queue_and_resumed_queues_again()
    {
        var hold = new TaskCompletionSource();
        await using var rig = await Rig.Open(new Policy(1, Rig.Ending), new Scripted("held", hold.Task), new Scripted(Rig.Provider));
        var (first, _) = await rig.Start("first", new Cast("held"));
        await rig.Until(Rig.Written(TurnStarted, first));
        var (second, _) = await rig.Start("second");
        await rig.Until(Rig.Became(second, SessionState.Queued));
        await rig.Call(Stop, second);
        var resumed = await rig.Call(Resume, second);
        await rig.Until(m => Rig.Became(second, SessionState.Queued)(m) && m.Seq > resumed.Reply!.Seq);

        hold.SetResult();

        await rig.Until(Rig.Became(second, SessionState.Done));
        var record = rig.Record();
        Assert.Equal([Value.Of(1), Value.Of(2)], record.Where(m => m.Message.Kind == ConfigurationService.Prepare && m.Message.Subject == second)
            .Select(m => m.Message.Attrs["attempt"]));
        Assert.True(record.Single(Rig.Written(RunClosed, first)).Seq < record.Single(Rig.Written(RunOpened, second)).Seq);
    }

    [Fact]
    public async Task Live_text_is_shown_to_watchers_and_only_its_completed_text_becomes_an_entry()
    {
        await using var rig = await Rig.Open();
        var (id, _) = await rig.Start("build it");

        var read = await rig.Until(m => Rig.Written(Entered, id)(m) && Rig.Body(m)["entry"]!["kind"]!.GetValue<string>() == Entry.Said);

        Assert.Equal(Scripted.Parts, read.Where(Rig.Written(Streamed, id)).Select(m => Rig.Body(m)["text"]!.GetValue<string>()));
        Assert.Equal((Scripted.Said, 3), (Rig.Body(read[^1])["entry"]!["text"]!.GetValue<string>(), Rig.Body(read[^1])["entry"]!["n"]!.GetValue<int>()));
    }

    [Theory]
    [InlineData("its session's life", Interrupt, "no turn of it is running")]
    [InlineData("no life", Stop, "it names no session")]
    public async Task A_verb_its_sessions_state_does_not_allow_is_refused_with_the_sentence_why_through(string route, string verb, string why)
    {
        await using var rig = await Rig.Open(drivers: new Scripted(Rig.Provider, handsBack: false));
        var (id, _) = await rig.Start("build it");
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson));

        var answer = await rig.Call(verb, route == "no life" ? "nobody" : id);

        Assert.Equal(Refused, answer.Reply?.Message.Kind);
        Assert.Contains(why, answer.Reply!.Message.Text);
    }
}
