using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Views.Tests;

public sealed class StreamTests
{
    readonly FakeClock clock = new();
    readonly ViewService views;
    readonly Action<Message> fold;

    readonly SnapshotMsg before;

    public StreamTests()
    {
        (views, fold) = SnapshotTests.Watch(clock);
        Send(new Requested("s", "builder", new(), "work", "brief", null));
        Send(new Entered("s", new(1, Entry.Brief, "brief")));
        before = views.Open(new("session/s"));
    }

    void Send(SessionFact fact) => fold(fact.ToMessage());

    [Fact]
    public void A_queued_header_tracks_the_live_measure_even_when_no_new_fact_arrives()
    {
        views.Room("s", new("memory", 3L << 20, 5L << 20, "12"));
        var waiting = Change(new Became("s", SessionState.Queued)).Upsert.Single(r => r.Kind == "session");
        Assert.Equal("views.room.memory", waiting.Detail?.Key);
        Assert.Equal("12", waiting.Detail?.Args!["behind"]);
        Assert.Equal("3", waiting.Detail?.Args!["available"]);
        views.Room("s", new("processors", 0.5, 1, "9"));
        var changed = Assert.Single(views.Paint()!.Upsert);
        Assert.True(changed.Version > waiting.Version);
        Assert.Equal("views.room.processors", changed.Detail?.Key);
        Assert.Equal("9", changed.Detail?.Args!["behind"]);
        var started = Change(new Became("s", SessionState.Starting)).Upsert.Single(r => r.Kind == "session");
        Assert.True(started.Version > changed.Version);
        Assert.Equal("views.state.Starting", started.Detail?.Key);
    }

    ChangeMsg Change(SessionFact fact)
    {
        Send(fact);
        return Assert.IsType<ChangeMsg>(views.Paint());
    }

    [Fact]
    public void Only_the_person_gets_the_persons_label_in_context()
    {
        var entry = new ContextEntry(2, Entry.Message, "hello", 2, null);
        Assert.Throws<System.Text.Json.JsonException>(() => entry.Words);
        Assert.Equal("views.entry.message", (entry with { Author = "person" }).Words.Key);
    }

    [Fact]
    public void A_message_keeps_its_sender_in_the_queue_transcript_and_context()
    {
        fold(new Message(Runtime.Protocol.RuntimeProtocol.Entered, "s")
        {
            Body = """{"session":"s","entry":{"n":2,"kind":"message","text":"hello","from":"service:work"}}""",
        });
        var rows = views.Open(new("session/s")).Rows;
        var entry = rows.Single(r => r.Text == "hello" && r.Kind == "entry");
        var pending = Assert.Single(rows.Single(r => r.Kind == "session").Queue!, input => input.Text == "hello");
        var context = ContextReply.Read("""{"entries":[],"waiting":[{"n":2,"source":"message","author":"service:work","text":"hello"}]}""");
        foreach (var words in new[] { entry.Words, pending.Author, context.Waiting.Single().Words })
        {
            Assert.Equal("views.entry.service", words.Key);
            Assert.Equal("work", words.Args!["name"]);
        }
    }

    [Fact]
    public void The_list_distinguishes_a_warm_wait_from_a_parked_one_without_losing_the_turn_or_offers()
    {
        Change(new RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        var start = Change(new TurnStarted("s", 1, 1, 1));
        Assert.Equal("views.noReport", start.Upsert.Single(r => r.Kind == "turn").Detail?.Key);
        Change(new Entered("s", new(2, Entry.Message, "first", From: RuntimeProtocol.Person), 1));
        Change(new Entered("s", new(3, Entry.Message, "second", From: RuntimeProtocol.Person), 1));
        Change(new Taken("s", 2));
        Change(new TurnEnded("s", 1, 1, null, "cut"));
        var idle = Change(new Became("s", SessionState.WaitingOnPerson));
        var warm = idle.Upsert.Single(r => r.Kind == "session");
        var parked = Change(new RunClosed("s", 1, "parked", RunCause.Runtime));
        var cold = parked.Upsert.Single(r => r.Kind == "session");
        Assert.Equal(warm.Detail, cold.Detail);
        Assert.NotNull(warm.Evidence.Opening);
        Assert.Null(cold.Evidence.Opening);
        var transcript = views.Open(new("session/s")).Rows;
        Assert.Single(transcript, r => r.Evidence.Opening?.Run == 1);
        Assert.Equal(["status.steered", "status.unconfirmed"], transcript.Where(r => r.Evidence.OfferedTo == 1).Select(r => r.State?.Key));
    }

    [Theory]
    [InlineData(Entry.Continue, SessionState.Stopped)]
    [InlineData(Entry.Reset, SessionState.Stopped)]
    [InlineData(Entry.Question, SessionState.WaitingOnPerson)]
    public void Dropping_an_undelivered_input_clears_only_its_queue_mark(string kind, SessionState state)
    {
        var queued = Change(new Entered("s", new(2, kind, "pending"))).Upsert.Single(r => r.Text == "pending");
        Assert.Equal("status.queued", queued.State?.Key);
        var change = Change(new Became("s", state));
        Assert.Null(Assert.Single(change.Upsert, r => r.Id == queued.Id).State);
        Assert.Equal(["status.queued", null], views.Open(new("session/s")).Rows.Where(r => r.Kind == "entry").Select(r => r.State?.Key));
    }

    [Fact]
    public void Completed_text_keeps_its_place_ahead_of_an_intervening_message()
    {
        var stream = Change(new Streamed("s", "draft")).Upsert.Single(r => r.Kind == "stream");
        clock.Now = clock.Now.AddSeconds(1);
        var message = Change(new Entered("s", new(2, Entry.Message, "also", From: RuntimeProtocol.Person)));
        var done = Change(new Entered("s", new(3, Entry.Said, "finished")));
        var text = done.Upsert.Single(r => r.Text == "finished");
        var order = message.Upsert.Single(r => r.Kind == "page").Children;
        Assert.Equal(order.Select(id => id == stream.Id ? text.Id : id), done.Upsert.Single(r => r.Kind == "page").Children);
        Assert.Equal(stream.Since, text.Since);
    }

    [Fact]
    public void A_new_launch_never_inherits_the_previous_runs_exit_wait()
    {
        Change(new RunWaiting("s", 1));
        var opening = Change(new RunOpening("s", 2, 1, "next"));
        Assert.Null(opening.Upsert.Single(r => r.Evidence.Run == 2).Wait);
        Assert.NotNull(views.Open(new("session/s")).Rows.Single(r => r.Evidence.Run == 1).Wait);
        var opened = Change(new RunOpened("s", 2, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Assert.Null(opened.Upsert.Single(r => r.Evidence.Run == 1).Wait);
        Assert.DoesNotContain(views.Open(new("session/s")).Rows, r => r.Wait is not null);
    }

    [Fact]
    public void A_retained_wake_is_evidence_only_while_the_session_is_moving()
    {
        Change(new Waiting("s", "day", null, true, 1, clock.Now));
        foreach (var state in new[] { SessionState.Starting, SessionState.Queued, SessionState.Stopping })
        {
            var header = Change(new Became("s", state)).Upsert.Single(r => r.Kind == "session");
            Assert.NotNull(header.Evidence.Waiting);
            Assert.Null(header.Wait);
            Assert.Null(header.Until);
            Assert.Equal($"views.state.{state}", header.Detail?.Key);
        }
    }

    [Fact]
    public void An_exit_wait_hides_the_limit_timer_until_settlement_and_a_move_clears_it()
    {
        var reset = clock.Now.AddMinutes(10);
        var retry = reset.AddSeconds(5);
        var move = new Moved("s", new("p", Account: "day"), new("p", Account: "night"), LimitStep.Account, false, ["day"]);
        var limit = Change(new Waiting("s", "day", reset, false, 1, retry) { OnReset = move });
        var waiting = limit.Upsert.Single(r => r.Kind == "limit");
        Assert.Equal(move.To, waiting.Evidence.Move?.To);
        Assert.Equal((reset, retry), (waiting.Evidence.Waiting!.Until, waiting.Until));
        var idle = Change(new Became("s", SessionState.WaitingOnPerson)).Upsert.Single(r => r.Kind == "session");
        Assert.Equal(waiting.Wait, idle.Detail);
        var closing = Change(new RunWaiting("s", 1));
        var header = closing.Upsert.Single(r => r.Kind == "session");
        Assert.Equal("state.waiting-for-exit", header.Detail?.Key);
        Assert.Equal(header.Detail, closing.Upsert.Single(r => r.Kind == "run").Wait);
        Assert.Null(header.Until);
        clock.Now = retry;
        var closed = Change(new RunClosed("s", 1, "lost", RunCause.Lost));
        Assert.Equal(retry, closed.Upsert.Single(r => r.Kind == "session").Until);
        var run = closed.Upsert.Single(r => r.Kind == "run");
        Assert.Equal((1, retry, null), (run.Evidence.Run, run.At, run.Wait));
        var moved = Change(move);
        Assert.Null(moved.Upsert.Single(r => r.Kind == "session").Wait);
        Assert.Equal(move.To, moved.Upsert.Single(r => r.Kind == "limit").Evidence.Move!.To);
    }

    [Fact]
    public void A_parked_conversation_still_offers_a_move()
    {
        Send(new RunOpened("s", 1, new("claude", "opus"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("s", 1, 1, 1));
        Send(new TurnEnded("s", 1, 1, new(1, "claude", null, "claude-opus-5-5", "high"), "yielded"));
        Send(new Became("s", SessionState.WaitingOnPerson));
        var closed = Change(new RunClosed("s", 1, "parked", RunCause.Runtime));
        Assert.Contains(closed.Upsert, row => row.Id == "session/s" && row.Acts.Contains("move"));
    }

    [Fact]
    public void A_move_names_who_initiated_it_and_the_models_that_ran()
    {
        Cast claude = new("claude", "opus"), codex = new("codex", "gpt");
        Send(new RunOpened("s", 1, claude, null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("s", 1, 1, 1));
        Send(new TurnEnded("s", 1, 1, new(1, "claude", null, "claude-opus-5-5", "high"), "yielded"));
        var asked = Change(new Moved("s", claude, codex, LimitStep.Agent, false, []) { ByPerson = true }).Upsert.Single(r => r.Kind == "limit");
        Assert.Equal("views.limit.handover", asked.Words.Key);
        Assert.Equal(("views.move.opening", "claude · claude-opus-5-5", "codex · gpt"),
            (asked.Detail?.Key, asked.Detail?.Args?["from"], asked.Detail?.Args?["to"]));
        Send(new RunOpened("s", 2, codex, null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("s", 2, 2, 1));
        var ran = Change(new TurnRan("s", 2, 2, new(2, "codex", null, "gpt-5.5", null))).Upsert.Single(r => r.Id == asked.Id);
        Assert.Equal(("views.move.ran", "claude · claude-opus-5-5", "codex · gpt-5.5"),
            (ran.Detail?.Key, ran.Detail?.Args?["from"], ran.Detail?.Args?["to"]));
        var later = Change(new TurnEnded("s", 2, 2, new(2, "codex", null, "gpt-6", null), "yielded"));
        Assert.DoesNotContain(later.Upsert, r => r.Id == asked.Id);

        var limit = Change(new Moved("s", codex, claude, LimitStep.Agent, false, [])).Upsert.Single(r => r.Kind == "limit");
        Assert.Equal(("views.limit.move", "views.move.opening"), (limit.Words.Key, limit.Detail?.Key));
        var handed = Change(new Moved("s", codex, claude, LimitStep.Agent, false, []) { ByAgent = true })
            .Upsert.Single(r => r.Kind == "limit");
        Assert.Equal("views.limit.agent", handed.Words.Key);
        var back = Change(new Moved("s", claude, codex, LimitStep.Agent, false, []) { Back = "no account" })
            .Upsert.Single(r => r.Kind == "limit");
        Assert.Equal(handed.Id, back.Id);
        Assert.Equal(("views.limit.back", "views.move.back", "no account", "codex · gpt"),
            (back.Words.Key, back.Detail?.Key, back.Detail?.Args?["why"], back.Detail?.Args?["to"]));
    }

    [Fact]
    public void Routing_a_question_advances_its_act_to_the_sent_record()
    {
        var act = new ActId(1, 1, "ask");
        const string input = """{"role":"reviewer","text":"check","deadline":"2030-01-01T00:00:00Z"}""";
        Send(new ActIntended("s", act, ActClass.Door, Session.Ask, input, Catch.Decided));
        var ended = Change(new ActEnded("s", act, ActEnd.Done, new(2, Entry.ActResult, "queued"), Question: 42));
        var prior = Assert.Single(ended.Upsert, r => r.Kind == "act");
        var routed = Change(new QuestionSent("s", 42, "question/42"));
        var row = Assert.Single(routed.Upsert, r => r.Id == prior.Id);
        Assert.True(row.Version > prior.Version);
        var header = routed.Upsert.Single(r => r.Kind == "session");
        Assert.Equal((header.Version, header.Evidence.Seq), (row.Version, row.Evidence.Seq));
        Assert.Equal(prior.Evidence.Intent, row.Evidence.Intent);
    }

    [Fact]
    public void A_helper_changes_both_sessions_and_its_answer_keeps_the_start_result_apart_from_a_later_cutoff()
    {
        var act = new ActId(1, 1, "call");
        var intent = new ActIntended("s", act, ActClass.Door, Session.HelperStart, "review", Catch.Decided);
        Change(intent);
        var start = Change(new Requested("child", "reviewer", new(), "work", "review", null, new("s", act)));
        Assert.Equal(2, start.Upsert.Count(r => r.Kind == "session"));
        Assert.Equal("child", start.Upsert.Single(r => r.Kind == "act").Evidence.Child);
        Change(new Closed("child", "passed"));
        Change(new ActEnded("s", act, ActEnd.Done, new(3, Entry.Answer, "passed", Act: act)));
        var later = act with { Turn = 2 };
        Change(intent with { Act = later, Door = null, Caught = Catch.Seen, Class = ActClass.Other });
        Change(new CutOff("s", later, new(4, Entry.CutOff, "check")));
        var rows = views.Open(new("session/s")).Rows;
        var acts = rows.Where(r => r.Kind == "act").ToList();
        Assert.Equal([act, later], acts.Select(r => r.Evidence.Intent!.Act));
        Assert.Equal("child", acts[0].Evidence.Entry?.Text);
        Assert.Single(rows, r => r.Evidence.Entry?.Text == "passed");
        Assert.Equal("views.unknown", acts[1].Detail?.Key);
        Assert.Empty(acts[1].Acts);
    }

    [Fact]
    public void Messages_between_paints_keep_their_individual_versions_and_record_order()
    {
        Send(new Entered("s", new(2, Entry.Message, "two", From: RuntimeProtocol.Person)));
        Send(new Requested("other", "reader", new(), "work", "other", null));
        Send(new Entered("s", new(3, Entry.Message, "three", From: RuntimeProtocol.Person)));
        var change = views.Paint()!;
        var again = views.Open(new(before.Place));
        var entries = before.Rows.Concat(change.Upsert).Where(r => r.Kind == "entry").ToArray();
        Assert.Equal(["brief", "two", "three"], entries.Select(r => r.Text));
        Assert.Equal(entries.Select(r => r.Id), change.Upsert.Single(r => r.Kind == "page").Children);
        Assert.Equal(again.Rows.Where(r => r.Kind == "entry").Select(r => r.Version), entries.Select(r => r.Version));
        Assert.Equal(again.Rows.Single(r => r.Id == "session/other").Version, change.Upsert.Single(r => r.Id == "session/other").Version);
    }
}

public sealed class ReplayTests
{
    [Fact]
    public async Task The_cut_is_exact_and_a_burst_of_fragments_becomes_one_replacement_per_paint()
    {
        var until = Patience.Token;
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, new FakeClock(), Host.Wiring.Core.Charter, FakeClock.Retry, FakeClock.Lease);
        await using var runtime = kernel.Attach(kernel.Members[2]);
        await using var window = kernel.Attach(kernel.Members[3]);
        var views = new ViewService(store.Broadcasts);
        async Task<long> Send(SessionFact fact) => (await runtime.SendAdmittedAsync(fact.ToMessage()).WaitAsync(until)).Seq;
        async Task Receive(long seq)
        {
            var read = await window.ReadAsync(until);
            Assert.Equal(seq, read!.Message.Seq);
            views.Watch.Row(read);
        }

        await Send(new Requested("s", "builder", new(), "work", "brief", null));
        await runtime.SendAdmittedAsync(new("unwatched@1", "s")).WaitAsync(until);
        var through = store.Load().LastPos;
        var cut = await window.DeclareAndJoinAsync("history", views.Watch.Kinds, fromStart: true, until).WaitAsync(until);
        var live = await Send(new Streamed("s", "first"));
        while (await window.ReadThroughAsync("history", cut).WaitAsync(until) is { } rowAtCut) views.Watch.Row(rowAtCut);
        views.Watch.CaughtUp(cut);
        Assert.Equal(through, await views.Ready.WaitAsync(until));
        var opened = views.Open(new("session/s"));
        await Receive(live);
        Assert.DoesNotContain(opened.Rows, r => r.Kind == "stream");
        var first = Assert.IsType<ChangeMsg>(views.Paint());
        Assert.Equal(opened.Seq + 1, first.Seq);
        var row = Assert.Single(first.Upsert, r => r.Kind == "stream");
        Assert.Equal("first", row.Text);
        var parts = Enumerable.Range(1, 100).Select(i => $" {i}").ToArray();
        var expected = new List<long>();
        foreach (var part in parts) expected.Add(await Send(new Streamed("s", part)));
        foreach (var seq in expected) await Receive(seq);
        var burst = Assert.IsType<ChangeMsg>(views.Paint());
        var next = Assert.Single(burst.Upsert, r => r.Id == row.Id);
        Assert.Equal(("first" + string.Concat(parts), expected[^1]), (next.Text, next.Evidence.Seq));
        Assert.True(next.Version > row.Version);
        Assert.DoesNotContain(burst.Upsert, r => r.Kind is "page" or "shell" or "list");
        Assert.Null(views.Paint());

        var complete = await Send(new Entered("s", new(2, Entry.Said, "corrected")));
        await Receive(complete);
        var end = Assert.IsType<ChangeMsg>(views.Paint());
        Assert.Equal((first.Seq + 1, burst.Seq + 1), (burst.Seq, end.Seq));
        Assert.Equal(row.Id, Assert.Single(end.Remove).Id);
        Assert.Single(end.Upsert, r => r.Text == "corrected");
        Assert.Equal("first", row.Text);
    }
}
