using System.Threading.Channels;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Views.Tests;

public sealed class StreamTests : IAsyncLifetime
{
    readonly FakeClock clock = new();
    readonly SqliteStore store = new(":memory:");
    readonly Microkernel kernel;
    readonly Handle runtime, window;
    readonly ViewService views;
    readonly Channel<long> live = Channel.CreateUnbounded<long>();
    readonly CancellationToken until = Patience.Token;
    WindowAsks reader = null!;
    Task reading = Task.CompletedTask;

    public StreamTests()
    {
        kernel = Microkernel.Open(store, clock, Services.Charter, FakeClock.Retry, FakeClock.Lease);
        (runtime, window) = (kernel.Attach(kernel.Members[2]), kernel.Attach(kernel.Members[3]));
        views = new(store.Broadcasts);
    }

    public async Task InitializeAsync() => reader = await WindowAsks.OpenAsync(window, FakeClock.Lease, clock).WaitAsync(until);

    public async Task DisposeAsync()
    {
        await reader.CloseAsync(Task.CompletedTask).WaitAsync(until);
        await reading.WaitAsync(until);
        await runtime.DisposeAsync();
        await kernel.DisposeAsync().AsTask().WaitAsync(until);
        store.Dispose();
    }

    async Task<long> Send(SessionFact fact) => (await runtime.SendAdmittedAsync(fact.ToMessage()).WaitAsync(until)).Seq;

    async Task<ChangeMsg> Change(SessionFact fact)
    {
        var seq = await Send(fact);
        await views.Changed.WaitAsync(until);
        Assert.Equal(seq, await live.Reader.ReadAsync(until));
        return Assert.IsType<ChangeMsg>(views.Paint());
    }

    async Task<SnapshotMsg> OpenDuringReplay(SessionFact racing, int tail = 50)
    {
        await Send(new Requested("s", "builder", new(), "work", "brief", null));
        await Send(new Entered("s", new(1, Entry.Brief, "brief")));
        await runtime.SendAdmittedAsync(new("unwatched@1", "s")).WaitAsync(until);
        var through = store.Load().LastPos;
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var resume = new ManualResetEventSlim();
        var snapshot = new TaskCompletionSource<SnapshotMsg>(TaskCreationOptions.RunContinuationsAsynchronously);
        var watch = views.Watch;
        reading = Task.Run(async () =>
        {
            var cut = await Rig.Replay(window, watch.Kinds, row =>
            {
                watch.Row(row);
                if (first.TrySetResult()) resume.Wait(until);
            });
            watch.CaughtUp(cut);
            snapshot.SetResult(views.Open(new("session/s", tail)));
            await reader.TakeCardsAsync(_ => Assert.Fail(), row =>
            {
                watch.Row(row);
                live.Writer.TryWrite(row.Message.Seq);
            });
        });
        await first.Task.WaitAsync(until);
        long seq;
        try { seq = await Send(racing); }
        finally { resume.Set(); }
        var opened = await snapshot.Task.WaitAsync(until);
        Assert.Equal(through, await views.Ready.WaitAsync(until));
        Assert.Equal(seq, await live.Reader.ReadAsync(until));
        return opened;
    }

    [Fact]
    public async Task The_list_distinguishes_a_warm_wait_from_a_parked_one_without_losing_the_turn_or_offers()
    {
        await OpenDuringReplay(new RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        views.Paint();
        var start = await Change(new TurnStarted("s", 1, 1, 1));
        Assert.Equal("views.noReport", start.Upsert.Single(r => r.Kind == "turn").Detail?.Key);
        await Change(new Entered("s", new(2, Entry.Message, "first"), 1));
        await Change(new Entered("s", new(3, Entry.Message, "second"), 1));
        await Change(new Taken("s", 2));
        await Change(new TurnEnded("s", 1, 1, null, "cut"));
        var idle = await Change(new Became("s", SessionState.WaitingOnPerson));
        var warm = idle.Upsert.Single(r => r.Kind == "session");
        var parked = await Change(new RunClosed("s", 1, "parked", RunCause.Runtime));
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
    public async Task Dropping_an_undelivered_input_clears_only_its_queue_mark(string kind, SessionState state)
    {
        await OpenDuringReplay(new Entered("s", new(2, kind, "pending")));
        var queued = views.Paint()!.Upsert.Single(r => r.Text == "pending");
        Assert.Equal("status.queued", queued.State?.Key);
        var change = await Change(new Became("s", state));
        Assert.Null(Assert.Single(change.Upsert, r => r.Id == queued.Id).State);
        Assert.Equal(["status.queued", null], views.Open(new("session/s")).Rows.Where(r => r.Kind == "entry").Select(r => r.State?.Key));
    }

    [Fact]
    public async Task Completed_text_keeps_its_place_ahead_of_an_intervening_message()
    {
        await OpenDuringReplay(new Streamed("s", "draft"));
        var stream = views.Paint()!.Upsert.Single(r => r.Kind == "stream");
        clock.Now = clock.Now.AddSeconds(1);
        var message = await Change(new Entered("s", new(2, Entry.Message, "also")));
        var done = await Change(new Entered("s", new(3, Entry.Said, "finished")));
        var text = done.Upsert.Single(r => r.Text == "finished");
        var order = message.Upsert.Single(r => r.Kind == "page").Children;
        Assert.Equal(order.Select(id => id == stream.Id ? text.Id : id), done.Upsert.Single(r => r.Kind == "page").Children);
        Assert.Equal(stream.Since, text.Since);
    }

    [Fact]
    public async Task A_new_launch_never_inherits_the_previous_runs_exit_wait()
    {
        await OpenDuringReplay(new RunWaiting("s", 1));
        views.Paint();
        var opening = await Change(new RunOpening("s", 2, 1, "next"));
        Assert.Null(opening.Upsert.Single(r => r.Evidence.Run == 2).Wait);
        Assert.NotNull(views.Open(new("session/s")).Rows.Single(r => r.Evidence.Run == 1).Wait);
        var opened = await Change(new RunOpened("s", 2, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Assert.Null(opened.Upsert.Single(r => r.Evidence.Run == 1).Wait);
        Assert.DoesNotContain(views.Open(new("session/s")).Rows, r => r.Wait is not null);
    }

    [Fact]
    public async Task A_retained_wake_is_evidence_only_while_the_session_is_moving()
    {
        await OpenDuringReplay(new Waiting("s", "day", null, true, 1, clock.Now));
        views.Paint();
        foreach (var state in new[] { SessionState.Starting, SessionState.Queued, SessionState.Stopping })
        {
            var header = (await Change(new Became("s", state))).Upsert.Single(r => r.Kind == "session");
            Assert.NotNull(header.Evidence.Waiting);
            Assert.Null(header.Wait);
            Assert.Null(header.Until);
            Assert.Equal($"views.state.{state}", header.Detail?.Key);
        }
    }

    [Fact]
    public async Task An_exit_wait_hides_the_limit_timer_until_settlement_and_a_move_clears_it()
    {
        var reset = clock.Now.AddMinutes(10);
        var retry = reset.AddSeconds(5);
        var move = new Moved("s", new("p", Account: "day"), new("p", Account: "night"), LimitStep.Account, false, ["day"]);
        await OpenDuringReplay(new Waiting("s", "day", reset, false, 1, retry) { OnReset = move });
        var waiting = views.Paint()!.Upsert.Single(r => r.Kind == "limit");
        Assert.Equal(move.To, waiting.Evidence.Move?.To);
        Assert.Equal((reset, retry), (waiting.Evidence.Waiting!.Until, waiting.Until));
        var idle = (await Change(new Became("s", SessionState.WaitingOnPerson))).Upsert.Single(r => r.Kind == "session");
        Assert.Equal(waiting.Wait, idle.Detail);
        var closing = await Change(new RunWaiting("s", 1));
        var header = closing.Upsert.Single(r => r.Kind == "session");
        Assert.Equal("state.waiting-for-exit", header.Detail?.Key);
        Assert.Equal(header.Detail, closing.Upsert.Single(r => r.Kind == "run").Wait);
        Assert.Null(header.Until);
        clock.Now = retry;
        var closed = await Change(new RunClosed("s", 1, "lost", RunCause.Lost));
        Assert.Equal(retry, closed.Upsert.Single(r => r.Kind == "session").Until);
        var run = closed.Upsert.Single(r => r.Kind == "run");
        Assert.Equal((1, retry, null), (run.Evidence.Run, run.At, run.Wait));
        var moved = await Change(move);
        Assert.Null(moved.Upsert.Single(r => r.Kind == "session").Wait);
        Assert.Equal(move.To, moved.Upsert.Single(r => r.Kind == "limit").Evidence.Move!.To);
    }

    [Fact]
    public async Task Routing_a_question_advances_its_act_to_the_sent_record()
    {
        var act = new ActId(1, 1, "ask");
        const string input = """{"role":"reviewer","text":"check","deadline":"2030-01-01T00:00:00Z"}""";
        await OpenDuringReplay(new ActIntended("s", act, ActClass.Door, Session.Ask, input, Catch.Decided));
        var ended = await Change(new ActEnded("s", act, ActEnd.Done, new(2, Entry.ActResult, "queued"), Question: 42));
        var prior = Assert.Single(ended.Upsert, r => r.Kind == "act");
        var routed = await Change(new QuestionSent("s", 42, "question/42"));
        var row = Assert.Single(routed.Upsert, r => r.Id == prior.Id);
        Assert.True(row.Version > prior.Version);
        var header = routed.Upsert.Single(r => r.Kind == "session");
        Assert.Equal((header.Version, header.Evidence.Seq), (row.Version, row.Evidence.Seq));
        Assert.Equal(prior.Evidence.Intent, row.Evidence.Intent);
    }

    [Fact]
    public async Task A_helper_changes_both_sessions_and_its_answer_keeps_the_start_result_apart_from_a_later_cutoff()
    {
        var act = new ActId(1, 1, "call");
        var intent = new ActIntended("s", act, ActClass.Door, Session.HelperStart, "review", Catch.Decided);
        await OpenDuringReplay(intent);
        views.Paint();
        var start = await Change(new Requested("child", "reviewer", new(), "work", "review", null, new("s", act)));
        Assert.Equal(2, start.Upsert.Count(r => r.Kind == "session"));
        Assert.Equal("child", start.Upsert.Single(r => r.Kind == "act").Evidence.Child);
        await Change(new Closed("child", "passed"));
        await Change(new ActEnded("s", act, ActEnd.Done, new(3, Entry.Answer, "passed", Act: act)));
        var later = act with { Turn = 2 };
        await Change(intent with { Act = later, Door = null, Caught = Catch.Seen, Class = ActClass.Other });
        await Change(new CutOff("s", later, new(4, Entry.CutOff, "check")));
        var rows = views.Open(new("session/s")).Rows;
        var acts = rows.Where(r => r.Kind == "act").ToList();
        Assert.Equal([act, later], acts.Select(r => r.Evidence.Intent!.Act));
        Assert.Equal("child", acts[0].Evidence.Entry?.Text);
        Assert.Single(rows, r => r.Evidence.Entry?.Text == "passed");
        Assert.Equal("views.unknown", acts[1].Detail?.Key);
        Assert.Empty(acts[1].Acts);
    }

    [Fact]
    public async Task Messages_between_paints_keep_their_individual_versions_and_record_order()
    {
        var before = await OpenDuringReplay(new Entered("s", new(2, Entry.Message, "two")));
        var other = await Send(new Requested("other", "reader", new(), "work", "other", null));
        var three = await Send(new Entered("s", new(3, Entry.Message, "three")));
        Assert.Equal(other, await live.Reader.ReadAsync(until));
        Assert.Equal(three, await live.Reader.ReadAsync(until));
        var change = views.Paint()!;
        var again = views.Open(new(before.Place));
        var entries = before.Rows.Concat(change.Upsert).Where(r => r.Kind == "entry").ToArray();
        Assert.Equal(["brief", "two", "three"], entries.Select(r => r.Text));
        Assert.Equal(entries.Select(r => r.Id), change.Upsert.Single(r => r.Kind == "page").Children);
        Assert.Equal(again.Rows.Where(r => r.Kind == "entry").Select(r => r.Version), entries.Select(r => r.Version));
        Assert.Equal(again.Rows.Single(r => r.Id == "session/other").Version, change.Upsert.Single(r => r.Id == "session/other").Version);
    }

    [Fact]
    public async Task The_cut_is_exact_and_a_burst_of_fragments_becomes_one_replacement_per_paint()
    {
        var opened = await OpenDuringReplay(new Streamed("s", "first"));
        Assert.DoesNotContain(opened.Rows, r => r.Kind == "stream");
        var first = Assert.IsType<ChangeMsg>(views.Paint());
        Assert.Equal(opened.Seq + 1, first.Seq);
        var row = Assert.Single(first.Upsert, r => r.Kind == "stream");
        Assert.Equal("first", row.Text);
        var parts = Enumerable.Range(1, 100).Select(i => $" {i}").ToArray();
        var expected = new List<long>();
        foreach (var part in parts) expected.Add(await Send(new Streamed("s", part)));
        foreach (var seq in expected) Assert.Equal(seq, await live.Reader.ReadAsync(until));
        var burst = Assert.IsType<ChangeMsg>(views.Paint());
        var next = Assert.Single(burst.Upsert, r => r.Id == row.Id);
        Assert.Equal(("first" + string.Concat(parts), expected[^1]), (next.Text, next.Evidence.Seq));
        Assert.True(next.Version > row.Version);
        Assert.DoesNotContain(burst.Upsert, r => r.Kind is "page" or "shell" or "list");
        Assert.Null(views.Paint());

        var complete = await Send(new Entered("s", new(2, Entry.Said, "corrected")));
        Assert.Equal(complete, await live.Reader.ReadAsync(until));
        var end = Assert.IsType<ChangeMsg>(views.Paint());
        Assert.Equal((first.Seq + 1, burst.Seq + 1), (burst.Seq, end.Seq));
        Assert.Equal(row.Id, Assert.Single(end.Remove).Id);
        Assert.Single(end.Upsert, r => r.Text == "corrected");
        Assert.Equal("first", row.Text);
    }
}
