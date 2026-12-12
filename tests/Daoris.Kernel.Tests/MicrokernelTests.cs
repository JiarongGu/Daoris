using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

public sealed class MicrokernelTests
{
    readonly FakeClock clock = new();

    static async Task<long> Start(Handle root) => (await root.SendAsync(Verb(Kinds.ConsumerOpen, new { }))).Made!.Value;

    /// <summary>The tester's handle, reading `asks`, the charter's fallback.</summary>
    static async Task<Handle> Root(Microkernel kernel)
    {
        var root = kernel.Attach(kernel.Members[0]);
        await root.SendAsync(Verb(Kinds.AddressBind, new { name = "asks", holder = root.Consumer }));
        return root;
    }

    static async Task Allow(Handle root, string kind) =>
        await root.SendAsync(new Message(Kinds.ConditionRegister, Kinds.Kernel, "kernel")
        {
            Body = $$"""{"origin":"policy-{{kind}}","conditions":[{{Rules.ToJson(Rule(Effect.Allow, kind))}}]}""",
        });

    /// <summary>The tester's handle, a caller's and a reader's, with act@1, done@1 and a consumer's own withdrawal allowed.</summary>
    static async Task<(Handle Root, Handle Caller, Handle Reader)> Callers(Microkernel kernel)
    {
        var root = await Root(kernel);
        var (a, c) = (await Start(root), await Start(root));
        foreach (var kind in new[] { "act@1", "done@1", Kinds.Withdraw }) await Allow(root, kind);
        return (root, kernel.Attach(a), kernel.Attach(c));
    }

    Message Act(long to, string subject = "task-1") => About(to, "act@1", subject) with { Request = true, Deadline = clock.Now.AddHours(1) };

    static Message Note(long to, string subject = "task-1") => About(to, "note@1", subject);

    static Message Reply(Stored request, string body = "") => Bench.Reply(request.Seq, subject: request.Message.Subject) with { Body = body };

    static Task Fired(CancellationToken ended)
    {
        var fired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ended.Register(() => fired.TrySetResult());
        return fired.Task.WaitAsync(Patience.Token);
    }

    [Fact]
    public async Task A_message_reaches_its_readers_handle_once_written_and_is_settled_there()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = await Root(kernel);
        var (a, c) = (await Start(root), await Start(root));
        await Allow(root, "note@1");
        var handleA = kernel.Attach(a);
        var handleC = kernel.Attach(c);

        var sent = await handleA.SendAsync(Note(c) with { Body = "hello" });
        var got = await handleC.Inbox.ReadAsync(Patience.Token);
        Assert.Equal((sent.Seq, a, "hello", 1), (got.Message.Seq, got.Message.From, got.Message.Message.Body, got.Attempt));
        Assert.Equal(sent.Seq, store.Get(sent.Seq)!.Seq);   // written before it was handed over

        await handleC.Done(got);
        await handleC.DisposeAsync();
        var next = await handleA.SendAsync(Note(c, "task-2"));
        Assert.Equal(next.Seq, (await kernel.Attach(c).Inbox.ReadAsync(Patience.Token)).Message.Seq);   // settled: never handed to the next handle
    }

    [Fact]
    public async Task A_reader_is_handed_everything_owed_in_order_and_what_it_gives_back_comes_again_when_it_said()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = await Root(kernel);
        var (a, c) = (await Start(root), await Start(root));
        await Allow(root, "note@1");
        var handleA = kernel.Attach(a);
        var handleC = kernel.Attach(c);

        foreach (var body in new[] { "first", "second", "third" })
            await handleA.SendAsync(Note(c) with { Body = body });
        var first = await handleC.Inbox.ReadAsync(Patience.Token);
        Assert.Equal(("first", "second", "third"), (first.Message.Message.Body, (await handleC.Inbox.ReadAsync(Patience.Token)).Message.Message.Body,
            (await handleC.Inbox.ReadAsync(Patience.Token)).Message.Message.Body));   // in order; how to work through them is the reader's

        var back = clock.Now.AddSeconds(30);   // within the kernel's one-minute nap, so its timer is set for exactly this time
        await handleC.GiveBack(first, back);
        await clock.UntilWaiting(back, Patience.Token);
        Assert.False(handleC.Inbox.TryRead(out _));
        clock.Now = back;
        var again = await handleC.Inbox.ReadAsync(Patience.Token);
        Assert.Equal(("first", 2), (again.Message.Message.Body, again.Attempt));
    }

    [Fact]
    public async Task An_ask_reaches_the_testers_handle_and_its_answer_releases_the_message()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = await Root(kernel);
        var (a, c) = (await Start(root), await Start(root));
        var handleA = kernel.Attach(a);
        var handleC = kernel.Attach(c);

        Assert.Equal(Verdict.Held, (await handleA.SendAsync(Note(c))).Verdict);
        var ask = await root.Inbox.ReadAsync(Patience.Token);
        Assert.Equal(Kinds.Ask, ask.Message.Message.Kind);
        await root.SendAsync(Answer(ask.Message.Seq, "once"));
        Assert.Equal("note@1", (await handleC.Inbox.ReadAsync(Patience.Token)).Message.Message.Kind);
        Assert.Equal(Kinds.Released, (await handleA.Inbox.ReadAsync(Patience.Token)).Message.Message.Kind);
    }

    [Fact]
    public async Task What_was_owed_and_not_settled_is_handed_over_again_after_a_restart()
    {
        var path = Path.Combine(Path.GetTempPath(), $"daoris-kernel-{Guid.NewGuid():N}.db");
        try
        {
            long seq;
            async Task<(Handle Root, Handle Service)> Run(Microkernel kernel)   // each run's service consumer, bound to the address its work waits at
            {
                var root = await Root(kernel);
                var service = kernel.Attach(await Start(root));
                await root.SendAsync(Verb(Kinds.AddressBind, new { name = "scheduler", holder = service.Consumer }));
                return (root, service);
            }
            using (var store = new SqliteStore(path))
            {
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
                var (root, service) = await Run(kernel);
                seq = (await root.SendAsync(new Message("note@1", "scheduler", "task-1"))).Seq;
                Assert.Equal(seq, (await service.Inbox.ReadAsync(Patience.Token)).Message.Seq);   // handed over, never settled
            }
            using (var store = new SqliteStore(path))
            {
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
                Assert.Equal(seq, (await (await Run(kernel)).Service.Inbox.ReadAsync(Patience.Token)).Message.Seq);
            }
        }
        finally
        {
            foreach (var f in new[] { path, path + "-wal", path + "-shm" }) File.Delete(f);
        }
    }

    [Fact]
    public async Task A_consumer_has_one_handle_at_a_time()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = await Root(kernel);
        var c = await Start(root);
        var first = kernel.Attach(c);
        Assert.Throws<InvalidOperationException>(() => kernel.Attach(c));
        var sent = await root.SendAsync(Note(c));
        Assert.Equal(sent.Seq, (await first.Inbox.ReadAsync(Patience.Token)).Message.Seq);
        await first.DisposeAsync();   // detached: the next handle reads what it left unsettled
        Assert.Equal(sent.Seq, (await kernel.Attach(c).Inbox.ReadAsync(Patience.Token)).Message.Seq);
    }

    [Fact]
    public async Task An_attach_names_a_live_consumer()
    {
        using var store = new SqliteStore(":memory:");
        long last;
        await using (var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry))
        {
            var root = await Root(kernel);
            var ended = await Start(root);
            await root.SendAsync(Verb(Kinds.ConsumerEnd, new { consumer = ended }));
            Assert.Throws<InvalidOperationException>(() => kernel.Attach(ended));
            Assert.Throws<InvalidOperationException>(() => kernel.Attach(ended + 1));   // not issued
            last = await Start(root);
        }
        await using var next = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        Assert.Throws<InvalidOperationException>(() => next.Attach(last));   // the last run's, ended by this open
    }

    [Fact]
    public async Task A_disposed_handle_does_nothing_and_never_touches_its_successors_take()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var (_, caller, reader) = await Callers(kernel);
        await caller.SendAsync(Act(reader.Consumer));
        var d = await reader.Inbox.ReadAsync(Patience.Token);
        await reader.DisposeAsync();
        var next = kernel.Attach(reader.Consumer);
        Assert.NotNull(await next.Take(await next.Inbox.ReadAsync(Patience.Token)));
        var carried = new Probe();
        foreach (var late in new Func<Task>[] { () => reader.GiveBack(d), () => reader.Done(d), () => reader.Take(d), () => reader.SendAsync(Reply(d.Message), carried),
            () => reader.CallAsync(Act(reader.Consumer, "task-2")) })
            await Assert.ThrowsAsync<ObjectDisposedException>(late);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => kernel.Run(reader, new Command.Nack(reader.Consumer, d.Reader, d.Message.Seq)));   // past its check as it detached: the loop drops it
        Assert.Equal(1, carried.Times);
        Assert.Equal(reader.Consumer, State.From(store.Load()).Requests[d.Message.Seq].TakenBy);   // still the successor's take, never handed out again
    }

    [Fact]
    public async Task A_take_whose_handle_is_disposed_is_interrupted_at_once_and_one_still_taken_at_a_stop_at_the_next_open()
    {
        var path = Path.Combine(Path.GetTempPath(), $"daoris-kernel-{Guid.NewGuid():N}.db");
        try
        {
            long seq, asker;
            using (var store = new SqliteStore(path))
            {
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
                var root = await Root(kernel);
                long doer;
                (asker, doer) = (await Start(root), await Start(root));
                await Allow(root, "act@1");
                var from = kernel.Attach(asker);
                var handle = kernel.Attach(doer);
                var left = from.CallAsync(Act(doer));
                Assert.NotNull(await handle.Take(await handle.Inbox.ReadAsync(Patience.Token)));
                await handle.DisposeAsync();   // the doer's handle goes with its act unfinished, the doer live
                Assert.Equal(Kinds.Interrupted, (await left.WaitAsync(Patience.Token)).Word);   // it may have started: no one else takes it
                var again = kernel.Attach(doer);
                seq = (await from.SendAsync(Act(doer, "task-2"))).Seq;
                Assert.Equal(seq, (await again.Take(await again.Inbox.ReadAsync(Patience.Token)))!.Request.Seq);   // the one interrupted is not handed out
            }
            using (var store = new SqliteStore(path))
            {
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
                var told = Enumerable.Range(1, (int)store.Load().LastSeq).Select(i => store.Get(i)!.Message).Last(m => m.Kind == Kinds.Interrupted);
                Assert.Equal(((long?)asker, (long?)seq), (told.About, told.Re));   // told to its asker, which the open then ended
            }
        }
        finally
        {
            foreach (var f in new[] { path, path + "-wal", path + "-shm" }) File.Delete(f);
        }
    }

    [Fact]
    public async Task A_batch_the_record_refuses_is_undone_and_its_sender_told()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = await Root(kernel);
        store.Refuse = true;
        await Assert.ThrowsAsync<IOException>(() => Start(root));
        store.Refuse = false;
        var id = await Start(root);
        Assert.Equal(2, id);   // the tester is 1; the refused start minted nothing that stayed
    }

    [Fact]
    public async Task What_is_about_a_consumer_is_owed_as_it_was_after_a_batch_the_record_refuses()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var (root, caller, reader) = await Callers(kernel);
        var call = caller.CallAsync(Act(reader.Consumer));
        var act = await reader.Inbox.ReadAsync(Patience.Token);
        store.Refuse = true;
        var (take, ghost) = (reader.Take(act), root.SendAsync(Note(reader.Consumer, "task-2")));   // a message about the reader in the batch undone
        await Assert.ThrowsAsync<IOException>(() => take);
        await Assert.ThrowsAsync<IOException>(() => ghost);
        store.Refuse = false;
        await reader.GiveBack(act);   // in memory only, it was not lost with the batch undone
        var taken = await reader.Take(await reader.Inbox.ReadAsync(Patience.Token));
        var replied = await reader.SendAsync(Reply(taken!.Request, "done"));
        Assert.Equal("done", (await call.WaitAsync(Patience.Token)).Reply?.Message.Body);
        var next = await root.SendAsync(Note(reader.Consumer, "task-3"));
        Assert.Equal((act.Message.Seq + 1, next.Seq), (replied.Seq, (await reader.Inbox.ReadAsync(Patience.Token)).Message.Seq));   // the reply took the
        // undone message's seq, and the reader reads only the next message about it: no row of the undone one stayed to hand it the reply
    }

    [Fact]
    public async Task A_reply_whose_settling_shares_a_batch_the_record_refuses_ends_its_call_while_the_record_still_refuses()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var (root, caller, reader) = await Callers(kernel);
        var doer = kernel.Attach(await Start(root));
        var cut = caller.CallAsync(Act(doer.Consumer, "task-2"));
        Assert.NotNull(await doer.Take(await doer.Inbox.ReadAsync(Patience.Token)));
        var call = caller.CallAsync(Act(reader.Consumer));
        var act = (await reader.Inbox.ReadAsync(Patience.Token)).Message;
        Task<Sent>? beside = null;
        store.Written = changes =>
        {
            if (beside is not null || !changes.Messages.Exists(m => m.Message.ReplyTo == act.Seq)) return;
            store.Refuse = true;   // the reply is written: its settling, next, shares a batch with this send and a take cut, which the record refuses
            beside = root.SendAsync(Note(reader.Consumer, "task-3"));
            _ = doer.DisposeAsync();
        };
        await reader.SendAsync(Reply(act, "done"));
        Assert.Equal("done", (await call.WaitAsync(Patience.Token)).Reply?.Message.Body);   // settled in memory, with no write
        await Assert.ThrowsAsync<IOException>(() => beside!);
        store.Refuse = false;
        await clock.UntilWaiting(clock.Now + FakeClock.Retry, Patience.Token);
        clock.Now += FakeClock.Retry;
        Assert.Equal(Kinds.Interrupted, (await cut.WaitAsync(Patience.Token)).Word);   // the take cut is still written, once the record takes a batch
    }

    [Fact]
    public async Task A_tick_the_record_refuses_is_tried_once_each_retry_span_while_a_send_is_tried_at_once()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = await Root(kernel);
        var c = await Start(root);
        var handle = kernel.Attach(c);
        var due = clock.Now.AddSeconds(30);
        var timer = await root.SendAsync(Note(c) with { Due = due });
        await clock.UntilWaiting(due, Patience.Token);
        store.Refuse = true;
        clock.Now = due;
        await clock.UntilWaiting(due + FakeClock.Retry, Patience.Token);
        Assert.Equal(1, store.Refused);
        clock.Now = due + FakeClock.Retry;
        await clock.UntilWaiting(due + 2 * FakeClock.Retry, Patience.Token);
        Assert.Equal(2, store.Refused);   // one attempt each wait, the timer overdue all along
        await Assert.ThrowsAsync<IOException>(() => root.SendAsync(Note(c, "task-2")));   // no wait for a sender
        store.Refuse = false;
        clock.Now = due + 2 * FakeClock.Retry;
        Assert.Equal(timer.Seq, (await handle.Inbox.ReadAsync(Patience.Token)).Message.Seq);
        var soon = clock.Now + FakeClock.Retry / 5;   // inside the span: the batch written ended the wait
        var next = await root.SendAsync(Note(c, "task-3") with { Due = soon });
        await clock.UntilWaiting(soon, Patience.Token);
        clock.Now = soon;
        Assert.Equal(next.Seq, (await handle.Inbox.ReadAsync(Patience.Token)).Message.Seq);
        Assert.Throws<ArgumentOutOfRangeException>(() => Microkernel.Open(inner, clock, Bench.Charter, TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => Microkernel.Open(inner, TimeProvider.System, Bench.Charter, TimeSpan.MaxValue));   // past the system's timer
    }

    [Fact]
    public async Task A_kernel_whose_record_cannot_be_read_back_stops_and_every_send_learns_it()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = await Root(kernel);
        store.Refuse = store.RefuseLoad = true;
        await Assert.ThrowsAsync<IOException>(() => Start(root).WaitAsync(Patience.Token));
        store.Refuse = store.RefuseLoad = false;
        var stopped = await Assert.ThrowsAsync<InvalidOperationException>(() => Start(root).WaitAsync(Patience.Token));
        Assert.Contains("stopped", stopped.Message);
    }

    [Fact]
    public async Task A_kernel_that_cannot_read_what_it_owes_stops_and_every_send_learns_it()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = await Root(kernel);
        var c = await Start(root);
        kernel.Attach(c);
        store.RefuseGet = true;
        await root.SendAsync(Note(c));   // written, then its delivery cannot read it back: the kernel stops
        var stopped = await Assert.ThrowsAsync<InvalidOperationException>(() => Start(root).WaitAsync(Patience.Token));
        Assert.Contains("stopped", stopped.Message);
    }

    [Fact]
    public async Task A_handle_gets_what_it_reads_in_the_records_order_across_its_addresses_and_what_is_about_it()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = await Root(kernel);
        var c = await Start(root);
        await Allow(root, "note@1");
        await root.SendAsync(Verb(Kinds.AddressBind, new { name = "team", holder = c }));
        var older = (await root.SendAsync(new Message("note@1", "team", "t"))).Seq;
        var newer = (await root.SendAsync(Note(c))).Seq;
        var handle = kernel.Attach(c);
        Assert.Equal((older, newer), ((await handle.Inbox.ReadAsync(Patience.Token)).Message.Seq, (await handle.Inbox.ReadAsync(Patience.Token)).Message.Seq));
    }

    [Fact]
    public async Task An_attachment_stays_the_kernels_until_its_reader_takes_it_and_is_the_readers_from_then_on()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = await Root(kernel);
        var (a, c) = (await Start(root), await Start(root));
        await Allow(root, "write@1");
        await root.SendAsync(Verb(Kinds.AddressBind, new { name = "files", holder = c }));
        await root.SendAsync(Verb(Kinds.AddressBind, new { name = "window", holder = root.Consumer, observes = new { kind = "write@*" } }));
        var (handleA, handleC, bytes, again) = (kernel.Attach(a), kernel.Attach(c), new Probe(), new Probe());
        await handleA.SendAsync(new Message("write@1", "files", "task-1") { Request = true, Deadline = clock.Now.AddHours(1) }, bytes);
        var seen = await root.Inbox.ReadAsync(Patience.Token);
        Assert.Null(await root.Take(seen));   // an observer's copy is not the act
        Assert.Null(await root.Done(seen));   // and brings the observer nothing
        var got = await handleC.Inbox.ReadAsync(Patience.Token);
        store.Refuse = true;
        await Assert.ThrowsAsync<IOException>(() => handleC.Take(got));
        store.Refuse = false;
        await handleC.GiveBack(got);
        Assert.Same(bytes, (await handleC.Take(await handleC.Inbox.ReadAsync(Patience.Token)))!.Attachment);   // still the kernel's to hand
        var note = new Message("write@1", "files", "task-2") { Key = "k" };
        Assert.Equal((await handleA.SendAsync(note)).Seq, (await handleA.SendAsync(note with { To = "window" }, again)).Seq);
        Assert.Equal(1, again.Times);   // a resend is the first send, and brings nothing to it
        await kernel.DisposeAsync();
        Assert.Equal(0, bytes.Times);
    }

    [Fact]
    public async Task An_attachment_whose_message_ends_before_its_reader_takes_it_is_disposed_once()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = await Root(kernel);
        var c = await Start(root);
        var handleC = kernel.Attach(c);
        var (lost, late, left) = (new Probe(throws: true), new Probe(), new Probe());
        await root.SendAsync(new Message("write@1", "nowhere", "task-1"), lost).WaitAsync(Patience.Token);
        Assert.Equal(1, lost.Times);
        var shapeless = new Probe();
        Assert.Equal(Verdict.Denied, (await root.SendAsync(new Message("write@1", null!, "task-0"), shapeless).WaitAsync(Patience.Token)).Verdict);
        Assert.Equal(1, shapeless.Times);
        var deadline = clock.Now.AddSeconds(30);
        await root.SendAsync(About(c, "write@1", "task-2") with { Request = true, Deadline = deadline }, late).WaitAsync(Patience.Token);
        await root.SendAsync(About(c, "write@1", "task-3"), left);
        await clock.UntilWaiting(deadline, Patience.Token);
        clock.Now = deadline;
        await late.Gone.WaitAsync(Patience.Token);   // handed to its reader, never taken
        await handleC.Inbox.ReadAsync(Patience.Token);
        Assert.Null(await handleC.Take(await handleC.Inbox.ReadAsync(Patience.Token)));   // a note is never taken
        Assert.Equal(0, left.Times);
        await kernel.DisposeAsync();
        Assert.Equal([1, 1, 1, 1], new[] { lost, shapeless, late, left }.Select(p => p.Times));
    }

    [Fact]
    public async Task A_call_returns_its_own_reply_or_the_kernels_word_and_nothing_of_it_reaches_the_callers_inbox()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var (root, caller, reader) = await Callers(kernel);
        var (ending, other) = (await Start(root), kernel.Attach(await Start(root)));
        var call = caller.CallAsync(Act(reader.Consumer));
        var act = (await reader.Inbox.ReadAsync(Patience.Token)).Message;
        Assert.Equal(Verdict.Denied, (await other.SendAsync(Reply(act))).Verdict);   // only its holder answers it
        await other.SendAsync(Reply(act) with { ReplyTo = null, About = caller.Consumer, Re = act.Seq });   // about it and no reply: the caller's to read
        var replied = await reader.SendAsync(Reply(act, "mine"));
        var answer = await call.WaitAsync(Patience.Token);
        Assert.Equal((act.Seq, replied.Seq, (string?)null), (answer.Seq, answer.Reply?.Seq, answer.Word));

        var refused = await caller.CallAsync(Act(reader.Consumer) with { Deadline = clock.Now });
        Assert.Equal((Kinds.Refused, "a request carries a deadline still to come"), (refused.Word, refused.Reason));
        var verb = await caller.CallAsync(Verb(Kinds.Withdraw, new { seq = act.Seq }) with
        {
            Request = true, Deadline = clock.Now.AddHours(2), Due = clock.Now.AddHours(1),
        }).WaitAsync(Patience.Token);   // a verb opens no request: scheduled, it answers at once
        Assert.Null(verb.Word);
        var held = caller.CallAsync(Act(reader.Consumer, "task-2") with { Kind = "held@1" });
        await root.SendAsync(Answer((await root.Inbox.ReadAsync(Patience.Token)).Message.Seq, "refuse"));
        var released = caller.CallAsync(Act(reader.Consumer, "task-3") with { Kind = "held@1" });
        await root.SendAsync(Answer((await root.Inbox.ReadAsync(Patience.Token)).Message.Seq, "once"));
        await reader.SendAsync(Reply((await reader.Inbox.ReadAsync(Patience.Token)).Message));
        var orphaned = caller.CallAsync(Act(ending));
        await root.SendAsync(Verb(Kinds.ConsumerEnd, new { consumer = ending }));
        var leaving = kernel.Attach(await Start(root));
        var cut = leaving.CallAsync(Act(reader.Consumer, "task-5"));   // its own consumer ends while it waits
        await root.SendAsync(Verb(Kinds.ConsumerEnd, new { consumer = leaving.Consumer }));
        var deadline = clock.Now.AddSeconds(30);
        var late = caller.CallAsync(Act(reader.Consumer, "task-4") with { Deadline = deadline });
        await clock.UntilWaiting(deadline, Patience.Token);
        clock.Now = deadline;
        var words = (await Task.WhenAll(held, released, orphaned, cut, late).WaitAsync(Patience.Token)).Select(r => (r.Word, r.Reply is null));
        Assert.Equal([(Kinds.Refused, true), (null, false), (Kinds.Ended, true), (Kinds.Interrupted, true), (Kinds.TimedOut, true)], words);
        var about = await caller.Inbox.ReadAsync(Patience.Token);
        Assert.Equal(("done@1", (long?)act.Seq), (about.Message.Message.Kind, about.Message.Message.Re));
        Assert.False(caller.Inbox.TryRead(out _));
    }

    [Fact]
    public async Task A_thousand_calls_to_an_echo_reader_each_return_their_own_answer()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var (_, caller, reader) = await Callers(kernel);
        var echo = Task.Run(async () =>
        {
            await foreach (var d in reader.Inbox.ReadAllAsync())
            {
                await reader.SendAsync(Reply(d.Message, d.Message.Message.Body));
                await reader.Done(d);
            }
        });
        var bodies = Enumerable.Range(0, 1000).Select(i => $"{i}").ToList();
        var answers = await Task.WhenAll(bodies.Select(body => caller.CallAsync(Act(reader.Consumer) with { Body = body }))).WaitAsync(Patience.Token);
        Assert.Equal(bodies, answers.Select(r => r.Reply?.Message.Body));
        await reader.DisposeAsync();
        await echo.WaitAsync(Patience.Token);
        Assert.False(caller.Inbox.TryRead(out _));
    }

    [Fact]
    public async Task A_reader_holding_three_takes_answers_them_backwards_and_each_call_gets_its_own()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var (_, caller, reader) = await Callers(kernel);
        string[] subjects = ["one", "two", "three"];
        var calls = subjects.Select(s => caller.CallAsync(Act(reader.Consumer, s))).ToList();
        var held = new Stack<Taken>();
        foreach (var _ in subjects) held.Push((await reader.Take(await reader.Inbox.ReadAsync(Patience.Token)))!);
        while (held.TryPop(out var taken)) await reader.SendAsync(Reply(taken.Request, taken.Request.Message.Subject));
        Assert.Equal(subjects, (await Task.WhenAll(calls).WaitAsync(Patience.Token)).Select(r => r.Reply?.Message.Body));
    }

    [Fact]
    public async Task A_call_on_a_taken_request_waits_past_its_deadline_for_the_answer()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var (_, caller, reader) = await Callers(kernel);
        var deadline = clock.Now.AddSeconds(30);
        var taken = caller.CallAsync(Act(reader.Consumer) with { Deadline = deadline });
        var act = await reader.Take(await reader.Inbox.ReadAsync(Patience.Token));
        var untaken = caller.CallAsync(Act(reader.Consumer, "task-2") with { Deadline = deadline });
        await reader.Inbox.ReadAsync(Patience.Token);   // handed to its reader, never taken
        await clock.UntilWaiting(deadline, Patience.Token);
        clock.Now = deadline;
        Assert.Equal(Kinds.TimedOut, (await untaken.WaitAsync(Patience.Token)).Word);   // nobody took it by its deadline
        Assert.False(taken.IsCompleted);
        Assert.False(act!.Ended.IsCancellationRequested);
        Assert.Equal(Verdict.Delivered, (await reader.SendAsync(Reply(act.Request, "taken"))).Verdict);
        Assert.Equal("taken", (await taken.WaitAsync(Patience.Token)).Reply?.Message.Body);
    }

    [Fact]
    public async Task A_take_ended_by_its_callers_withdrawal_fires_the_readers_token_and_a_reply_written_first_wins()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var (_, caller, reader) = await Callers(kernel);
        using var stop = new CancellationTokenSource();
        var withdrawn = caller.CallAsync(Act(reader.Consumer, "task-2"), cancel: stop.Token);
        var taken = await reader.Take(await reader.Inbox.ReadAsync(Patience.Token));
        stop.Cancel();
        Assert.Equal(Kinds.Ended, (await withdrawn.WaitAsync(Patience.Token)).Word);
        await Fired(taken!.Ended);

        var sent = caller.CallAsync(Act(reader.Consumer, "task-4"));
        var cut = await reader.Take(await reader.Inbox.ReadAsync(Patience.Token));
        await caller.SendAsync(Verb(Kinds.Withdraw, new { seq = cut!.Request.Seq }));   // a withdrawal not the token's: the record's notice ends the call
        await Fired(cut.Ended);
        Assert.Equal(Kinds.Ended, (await sent.WaitAsync(Patience.Token)).Word);

        using var own = new CancellationTokenSource();
        var mine = reader.CallAsync(Act(reader.Consumer, "task-5"), cancel: own.Token);   // about itself: two notices, the take served first
        var self = await reader.Take(await reader.Inbox.ReadAsync(Patience.Token));
        own.Cancel();
        await Fired(self!.Ended);
        Assert.Equal(Kinds.Ended, (await mine.WaitAsync(Patience.Token)).Word);

        using var after = new CancellationTokenSource();
        var answered = caller.CallAsync(Act(reader.Consumer, "task-3"), cancel: after.Token);
        var act = await reader.Inbox.ReadAsync(Patience.Token);
        var kept = await reader.Take(act);
        await reader.SendAsync(Reply(act.Message, "first"));
        after.Cancel();
        Assert.Equal("first", (await answered.WaitAsync(Patience.Token)).Reply?.Message.Body);
        Assert.False(kept!.Ended.IsCancellationRequested);
        Assert.False(reader.Inbox.TryRead(out _));   // the notices that ended its takes were the kernel's to read
    }

    sealed class Probe(bool throws = false) : IDisposable
    {
        readonly TaskCompletionSource gone = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int times;
        public Task Gone => gone.Task;
        public int Times => Volatile.Read(ref times);

        public void Dispose()
        {
            Interlocked.Increment(ref times);
            gone.TrySetResult();
            if (throws) throw new IOException("the disk is full");
        }
    }

    /// <summary>The record, refusing every write (and, when told, every read) while told to, as a full or vanished disk would, counting the writes it
    /// refused, and showing the test each batch it wrote, on the loop, before the loop goes on.</summary>
    sealed class Refusing(IStore inner) : IStore
    {
        int refused;
        public bool Refuse, RefuseLoad, RefuseGet;
        public Action<Changes>? Written;
        public int Refused => Volatile.Read(ref refused);
        public Loaded Load() => RefuseLoad ? throw new IOException("the disk is gone") : inner.Load();
        public void Commit(Changes changes)
        {
            if (Refuse)
            {
                Interlocked.Increment(ref refused);
                throw new IOException("the disk is full");
            }
            inner.Commit(changes);
            Written?.Invoke(changes);
        }
        public Stored? Get(long seq) => RefuseGet ? throw new IOException("the disk is gone") : inner.Get(seq);
        public void Dispose() { }
    }
}
