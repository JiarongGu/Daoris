using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

public sealed class MicrokernelTests
{
    readonly FakeClock clock = new();

    static async Task<long> Start(Seat root, string? name = null) =>
        (await root.SendAsync(Verb(Kinds.PrincipalCreate, new { name }))).Made!.Value;

    static async Task Allow(Seat root, string kind) =>
        await root.SendAsync(new Message(Kinds.ConditionRegister, Kinds.Kernel, "kernel")
        {
            Body = $$"""{"origin":"policy-{{kind}}","conditions":[{{Rules.ToJson(Rule(Effect.Allow, kind))}}]}""",
        });

    /// <summary>The owner's seat, a caller's and a reader's, with act@1, done@1 and a principal's own cancel allowed.</summary>
    static async Task<(Seat Root, Seat Caller, Seat Reader)> Callers(Microkernel kernel)
    {
        var root = kernel.Attach(kernel.Member("owner"));
        var (a, c) = (await Start(root), await Start(root));
        foreach (var kind in new[] { "act@1", "done@1", Kinds.Cancel }) await Allow(root, kind);
        return (root, kernel.Attach(a), kernel.Attach(c));
    }

    Message Act(long to, string subject = "task-1") => new("act@1", Boxes.Of(to), subject) { Request = true, Deadline = clock.Now.AddHours(1) };

    static Message Reply(Stored request, string body = "") =>
        new("done@1", Boxes.Of(request.From!.Value), request.Message.Subject) { ReplyTo = request.Seq, Body = body };

    static Task Fired(CancellationToken ended)
    {
        var fired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ended.Register(() => fired.TrySetResult());
        return fired.Task.WaitAsync(Patience.Token);
    }

    [Fact]
    public async Task A_message_reaches_its_readers_seat_once_written_and_is_settled_there()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = kernel.Attach(kernel.Member("owner"));
        var (a, c) = (await Start(root), await Start(root));
        await Allow(root, "note@1");
        var seatA = kernel.Attach(a);
        var seatC = kernel.Attach(c);

        var sent = await seatA.SendAsync(new Message("note@1", Boxes.Of(c), "task-1") { Body = "hello" });
        var got = await seatC.Inbox.ReadAsync(Patience.Token);
        Assert.Equal((sent.Seq, a, "hello", 1), (got.Message.Seq, got.Message.From, got.Message.Message.Body, got.Attempt));
        Assert.Equal(sent.Seq, store.Get(sent.Seq)!.Seq);   // written before it was handed over

        await seatC.Done(got);
        Assert.Empty(State.From(store.Load()).Pending);
    }

    [Fact]
    public async Task A_reader_is_handed_everything_owed_in_order_and_what_it_gives_back_comes_again_when_it_said()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = kernel.Attach(kernel.Member("owner"));
        var (a, c) = (await Start(root), await Start(root));
        await Allow(root, "note@1");
        var seatA = kernel.Attach(a);
        var seatC = kernel.Attach(c);

        foreach (var body in new[] { "first", "second", "third" })
            await seatA.SendAsync(new Message("note@1", Boxes.Of(c), "task-1") { Body = body });
        var first = await seatC.Inbox.ReadAsync(Patience.Token);
        Assert.Equal(("first", "second", "third"), (first.Message.Message.Body, (await seatC.Inbox.ReadAsync(Patience.Token)).Message.Message.Body,
            (await seatC.Inbox.ReadAsync(Patience.Token)).Message.Message.Body));   // in order; how to work through them is the reader's

        var back = clock.Now.AddSeconds(30);   // within the kernel's one-minute nap, so its timer is set for exactly this time
        await seatC.GiveBack(first, back);
        await clock.UntilWaiting(back, Patience.Token);
        Assert.False(seatC.Inbox.TryRead(out _));
        clock.Now = back;
        var again = await seatC.Inbox.ReadAsync(Patience.Token);
        Assert.Equal(("first", 2), (again.Message.Message.Body, again.Attempt));
    }

    [Fact]
    public async Task An_ask_reaches_roots_seat_and_its_answer_releases_the_message()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = kernel.Attach(kernel.Member("owner"));
        var (a, c) = (await Start(root), await Start(root));
        var seatA = kernel.Attach(a);
        var seatC = kernel.Attach(c);

        Assert.Equal(Verdict.Held, (await seatA.SendAsync(new Message("note@1", Boxes.Of(c), "task-1"))).Verdict);
        var ask = await root.Inbox.ReadAsync(Patience.Token);
        Assert.Equal(Kinds.Ask, ask.Message.Message.Kind);
        await root.SendAsync(Answer(ask.Message.Seq, "once"));
        Assert.Equal("note@1", (await seatC.Inbox.ReadAsync(Patience.Token)).Message.Message.Kind);
        Assert.Equal(Kinds.Released, (await seatA.Inbox.ReadAsync(Patience.Token)).Message.Message.Kind);
    }

    [Fact]
    public async Task What_was_owed_and_not_settled_is_handed_over_again_after_a_restart()
    {
        var path = Path.Combine(Path.GetTempPath(), $"daoris-kernel-{Guid.NewGuid():N}.db");
        try
        {
            long seq, service;
            using (var store = new SqliteStore(path))
            {
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
                var root = kernel.Attach(kernel.Member("owner"));
                service = await Start(root, "scheduler");
                var seat = kernel.Attach(service);
                seq = (await root.SendAsync(new Message("note@1", Boxes.Of(service), "task-1"))).Seq;
                Assert.Equal(seq, (await seat.Inbox.ReadAsync(Patience.Token)).Message.Seq);   // handed over, never settled
            }
            using (var store = new SqliteStore(path))
            {
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
                var seat = kernel.Attach(service);
                Assert.Equal(seq, (await seat.Inbox.ReadAsync(Patience.Token)).Message.Seq);
            }
        }
        finally
        {
            foreach (var f in new[] { path, path + "-wal", path + "-shm" }) File.Delete(f);
        }
    }

    [Fact]
    public async Task An_act_a_reader_took_is_never_handed_out_again_and_a_restart_interrupts_it()
    {
        var path = Path.Combine(Path.GetTempPath(), $"daoris-kernel-{Guid.NewGuid():N}.db");
        try
        {
            long seq, asker;
            using (var store = new SqliteStore(path))
            {
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
                var root = kernel.Attach(kernel.Member("owner"));
                long doer;
                (asker, doer) = (await Start(root, "asker"), await Start(root, "doer"));
                await Allow(root, "act@1");
                var from = kernel.Attach(asker);
                var seat = kernel.Attach(doer);
                seq = (await from.SendAsync(new Message("act@1", Boxes.Of(doer), "task-1") { Request = true, Deadline = clock.Now.AddHours(1) })).Seq;
                Assert.NotNull(await seat.Take(await seat.Inbox.ReadAsync(Patience.Token)));
                await seat.DisposeAsync();   // the doer's seat goes with its act unfinished
                var again = kernel.Attach(doer);
                var marker = (await from.SendAsync(new Message("act@1", Boxes.Of(doer), "task-1b") { Request = true, Deadline = clock.Now.AddHours(1) })).Seq;
                Assert.Equal(marker, (await again.Inbox.ReadAsync(Patience.Token)).Message.Seq);   // the taken act is not handed out again
            }
            using (var store = new SqliteStore(path))
            {
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
                var told = await kernel.Attach(asker).Inbox.ReadAsync(Patience.Token);
                Assert.Equal((Kinds.Interrupted, (long?)seq), (told.Message.Message.Kind, told.Message.Message.Cause));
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
        var root = kernel.Attach(kernel.Member("owner"));
        store.Refuse = true;
        await Assert.ThrowsAsync<IOException>(() => Start(root));
        store.Refuse = false;
        var id = await Start(root);
        Assert.Equal(2, id);   // the owner is 1; the refused start minted nothing that stayed
    }

    [Fact]
    public async Task A_tick_the_record_refuses_is_tried_once_each_retry_span_while_a_send_is_tried_at_once()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = kernel.Attach(kernel.Member("owner"));
        var c = await Start(root);
        var seat = kernel.Attach(c);
        var due = clock.Now.AddSeconds(30);
        var timer = await root.SendAsync(new Message("note@1", Boxes.Of(c), "task-1") { NotBefore = due });
        await clock.UntilWaiting(due, Patience.Token);
        store.Refuse = true;
        clock.Now = due;
        await clock.UntilWaiting(due + FakeClock.Retry, Patience.Token);
        Assert.Equal(1, store.Refused);
        clock.Now = due + FakeClock.Retry;
        await clock.UntilWaiting(due + 2 * FakeClock.Retry, Patience.Token);
        Assert.Equal(2, store.Refused);   // one attempt each wait, the timer overdue all along
        await Assert.ThrowsAsync<IOException>(() => root.SendAsync(new Message("note@1", Boxes.Of(c), "task-2")));   // no wait for a sender
        store.Refuse = false;
        clock.Now = due + 2 * FakeClock.Retry;
        Assert.Equal(timer.Seq, (await seat.Inbox.ReadAsync(Patience.Token)).Message.Seq);
        var soon = clock.Now + FakeClock.Retry / 5;   // inside the span: the batch written ended the wait
        var next = await root.SendAsync(new Message("note@1", Boxes.Of(c), "task-3") { NotBefore = soon });
        await clock.UntilWaiting(soon, Patience.Token);
        clock.Now = soon;
        Assert.Equal(next.Seq, (await seat.Inbox.ReadAsync(Patience.Token)).Message.Seq);
        Assert.Throws<ArgumentOutOfRangeException>(() => Microkernel.Open(inner, clock, Bench.Charter, TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => Microkernel.Open(inner, TimeProvider.System, Bench.Charter, TimeSpan.MaxValue));   // past the system's timer
    }

    [Fact]
    public async Task A_kernel_whose_record_cannot_be_read_back_stops_and_every_send_learns_it()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = kernel.Attach(kernel.Member("owner"));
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
        var root = kernel.Attach(kernel.Member("owner"));
        var c = await Start(root);
        kernel.Attach(c);
        store.RefuseGet = true;
        await root.SendAsync(new Message("note@1", Boxes.Of(c), "t"));   // written, then its delivery cannot read it back: the kernel stops
        var stopped = await Assert.ThrowsAsync<InvalidOperationException>(() => Start(root).WaitAsync(Patience.Token));
        Assert.Contains("stopped", stopped.Message);
    }

    [Fact]
    public async Task A_seat_gets_what_it_reads_in_the_records_order_across_its_boxes()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var owner = kernel.Member("owner");
        var root = kernel.Attach(owner);
        var c = await Start(root);
        await Allow(root, "note@1");
        await root.SendAsync(Verb(Kinds.AddressBind, new { name = "team", holder = Boxes.Of(c) }));
        var older = (await root.SendAsync(new Message("note@1", "team", "t"))).Seq;
        var newer = (await root.SendAsync(new Message("note@1", Boxes.Of(c), "t"))).Seq;
        var seat = kernel.Attach(c);
        Assert.Equal((older, newer), ((await seat.Inbox.ReadAsync(Patience.Token)).Message.Seq, (await seat.Inbox.ReadAsync(Patience.Token)).Message.Seq));
    }

    [Fact]
    public async Task An_attachment_stays_the_kernels_until_its_reader_takes_it_and_is_the_readers_from_then_on()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var owner = kernel.Member("owner");
        var root = kernel.Attach(owner);
        var (a, c) = (await Start(root), await Start(root));
        await Allow(root, "write@1");
        await root.SendAsync(Verb(Kinds.AddressBind, new { name = "window", holder = Boxes.Of(owner), observes = new { kind = "write@*" } }));
        var (seatA, seatC, bytes, again) = (kernel.Attach(a), kernel.Attach(c), new Probe(), new Probe());
        await seatA.SendAsync(new Message("write@1", Boxes.Of(c), "task-1") { Request = true, Deadline = clock.Now.AddHours(1) }, bytes);
        var seen = await root.Inbox.ReadAsync(Patience.Token);
        Assert.Null(await root.Take(seen));   // an observer's copy is not the act
        Assert.Null(await root.Done(seen));   // and brings the observer nothing
        var got = await seatC.Inbox.ReadAsync(Patience.Token);
        store.Refuse = true;
        await Assert.ThrowsAsync<IOException>(() => seatC.Take(got));
        store.Refuse = false;
        await seatC.GiveBack(got);
        Assert.Same(bytes, (await seatC.Take(await seatC.Inbox.ReadAsync(Patience.Token)))!.Attachment);   // still the kernel's to hand
        var note = new Message("write@1", Boxes.Of(c), "task-2") { Key = "k" };
        Assert.Equal((await seatA.SendAsync(note)).Seq, (await seatA.SendAsync(note with { To = "window" }, again)).Seq);
        Assert.Equal(1, again.Times);   // a resend is the first send, and brings nothing to it
        await kernel.DisposeAsync();
        Assert.Equal(0, bytes.Times);
    }

    [Fact]
    public async Task An_attachment_whose_message_ends_before_its_reader_takes_it_is_disposed_once()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = kernel.Attach(kernel.Member("owner"));
        var c = await Start(root);
        var seatC = kernel.Attach(c);
        var (lost, late, left) = (new Probe(throws: true), new Probe(), new Probe());
        await root.SendAsync(new Message("write@1", "nowhere", "task-1"), lost).WaitAsync(Patience.Token);
        Assert.Equal(1, lost.Times);
        var shapeless = new Probe();
        Assert.Equal(Verdict.Denied, (await root.SendAsync(new Message("write@1", null!, "task-0"), shapeless).WaitAsync(Patience.Token)).Verdict);
        Assert.Equal(1, shapeless.Times);
        var deadline = clock.Now.AddSeconds(30);
        await root.SendAsync(new Message("write@1", Boxes.Of(c), "task-2") { Request = true, Deadline = deadline }, late).WaitAsync(Patience.Token);
        await root.SendAsync(new Message("write@1", Boxes.Of(c), "task-3"), left);
        await clock.UntilWaiting(deadline, Patience.Token);
        clock.Now = deadline;
        await late.Gone.WaitAsync(Patience.Token);   // handed to its reader, never taken
        await seatC.Inbox.ReadAsync(Patience.Token);
        Assert.Null(await seatC.Take(await seatC.Inbox.ReadAsync(Patience.Token)));   // a note is never taken
        Assert.Equal(0, left.Times);
        await kernel.DisposeAsync();
        Assert.Equal([1, 1, 1, 1], new[] { lost, shapeless, late, left }.Select(p => p.Times));
    }

    [Fact]
    public async Task A_maker_holding_only_its_own_seat_receives_its_childs_seat_with_its_id_and_a_create_the_gate_refuses_or_a_resend_hands_none()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var root = kernel.Attach(kernel.Member("owner"));
        var maker = kernel.Attach(await Start(root));
        foreach (var kind in new[] { Kinds.PrincipalCreate, "note@1" }) await Allow(root, kind);
        var agents = new Test("principal.kind", Op.Eq, Value.Of("agent"));
        await root.SendAsync(new Message(Kinds.ConditionRegister, Kinds.Kernel, "kernel")
        {
            Body = $$"""{"origin":"agents","conditions":[{{Rules.ToJson(Rule(Effect.Deny, "note@1", "*", agents))}},{{Rules.ToJson(Rule(Effect.Deny, Kinds.PrincipalCreate, "*", agents))}}]}""",
        });

        var made = await maker.SendAsync(Verb(Kinds.PrincipalCreate, new { seat = true, attrs = new { kind = "agent" } }));
        var child = made.Seat!;
        Assert.Equal(made.Made, child.Principal);
        var note = new Message("note@1", Boxes.Of(maker.Principal), "task-1");
        var (spoke, same) = (await child.SendAsync(note), await maker.SendAsync(note));
        Assert.Equal((child.Principal, Verdict.Denied, Verdict.Delivered), (store.Get(spoke.Seq)!.From!.Value, spoke.Verdict, same.Verdict));   // stamped as the child, judged at its level
        var told = await root.SendAsync(note with { To = Boxes.Of(child.Principal) });
        Assert.Equal(told.Seq, (await child.Inbox.ReadAsync(Patience.Token)).Message.Seq);   // and it reads the child's box

        var refused = await child.SendAsync(Verb(Kinds.PrincipalCreate, new { seat = true }));
        Assert.Equal((Verdict.Denied, (long?)null, (Seat?)null), (refused.Verdict, refused.Made, refused.Seat));
        var owner = await maker.SendAsync(Verb(Kinds.PrincipalCreate, new { name = "owner", seat = true }));
        Assert.Equal((Verdict.Delivered, (long?)root.Principal, (Seat?)null), (owner.Verdict, owner.Made, owner.Seat));   // a live name the maker did not make: its id, no seat
        var bare = await maker.SendAsync(Verb(Kinds.PrincipalCreate, new { }) with { Key = "bare" });
        Assert.Equal((Verdict.Delivered, made.Made + 1, (Seat?)null), (bare.Verdict, bare.Made, bare.Seat));   // a create that asks for none
        var seated = await maker.SendAsync(Verb(Kinds.PrincipalCreate, new { seat = true }) with { Key = "seated" });
        Assert.Equal(seated.Made, seated.Seat?.Principal);
        foreach (var (key, first) in new[] { ("bare", bare), ("seated", seated) })   // a resend is the first send, and hands no seat whatever it asks
        {
            var resent = await maker.SendAsync(Verb(Kinds.PrincipalCreate, new { seat = true }) with { Key = key });
            Assert.Equal((Verdict.Delivered, first.Made, (Seat?)null), (resent.Verdict, resent.Made, resent.Seat));
        }
    }

    [Fact]
    public async Task A_seat_rides_beside_a_message_to_the_reader_it_was_sent_to_and_one_whose_message_ends_first_leaves()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var (root, caller, maker) = await Callers(kernel);
        await Allow(root, Kinds.PrincipalCreate);
        var call = caller.CallAsync(Act(maker.Principal));
        var act = (await maker.Inbox.ReadAsync(Patience.Token)).Message;
        var made = (await maker.SendAsync(Verb(Kinds.PrincipalCreate, new { seat = true }))).Seat!;
        await maker.SendAsync(Reply(act), made);
        var given = Assert.IsType<Seat>((await call.WaitAsync(Patience.Token)).Attachment);
        Assert.Same(made, given);   // the very seat its maker received
        var spoke = await given.SendAsync(new Message("done@1", Boxes.Of(maker.Principal), "task-1"));
        Assert.Equal((made.Principal, Verdict.Delivered), (store.Get(spoke.Seq)!.From!.Value, spoke.Verdict));   // its reader speaks as the child
        var told = await root.SendAsync(new Message("done@1", Boxes.Of(made.Principal), "task-1"));
        Assert.Equal(told.Seq, (await given.Inbox.ReadAsync(Patience.Token)).Message.Seq);   // and reads the child's box

        var lost = (await maker.SendAsync(Verb(Kinds.PrincipalCreate, new { seat = true }))).Seat!;
        var deadline = clock.Now.AddSeconds(30);
        await maker.SendAsync(Act(caller.Principal) with { Deadline = deadline }, lost);
        var handed = await caller.Inbox.ReadAsync(Patience.Token);
        await clock.UntilWaiting(deadline, Patience.Token);
        clock.Now = deadline;
        await lost.Inbox.Completion.WaitAsync(Patience.Token);   // disposed: it left
        Assert.Null(await caller.Take(handed));   // and reaches no reader
    }

    [Fact]
    public async Task A_call_returns_its_own_reply_or_the_kernels_word_and_nothing_of_it_reaches_the_callers_inbox()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var (root, caller, reader) = await Callers(kernel);
        var (ending, other) = (await Start(root), kernel.Attach(await Start(root)));
        var call = caller.CallAsync(Act(reader.Principal));
        var act = (await reader.Inbox.ReadAsync(Patience.Token)).Message;
        Assert.Equal(Verdict.Denied, (await other.SendAsync(Reply(act))).Verdict);   // only its holder answers it
        await other.SendAsync(Reply(act) with { ReplyTo = null, Cause = act.Seq });   // about it and no reply: the caller's to read
        var replied = await reader.SendAsync(Reply(act, "mine"));
        var answer = await call.WaitAsync(Patience.Token);
        Assert.Equal((act.Seq, replied.Seq, (string?)null), (answer.Seq, answer.Reply?.Seq, answer.Word));

        var refused = await caller.CallAsync(Act(reader.Principal) with { Deadline = clock.Now });
        Assert.Equal((Kinds.Refused, "a request carries a deadline still to come"), (refused.Word, refused.Reason));
        var verb = await caller.CallAsync(Verb(Kinds.Cancel, new { seq = act.Seq }) with
        {
            Request = true, Deadline = clock.Now.AddHours(2), NotBefore = clock.Now.AddHours(1),
        }).WaitAsync(Patience.Token);   // a verb opens no request: scheduled, it answers at once
        Assert.Null(verb.Word);
        var held = caller.CallAsync(Act(reader.Principal, "task-2") with { Kind = "held@1" });
        await root.SendAsync(Answer((await root.Inbox.ReadAsync(Patience.Token)).Message.Seq, "refuse"));
        var released = caller.CallAsync(Act(reader.Principal, "task-3") with { Kind = "held@1" });
        await root.SendAsync(Answer((await root.Inbox.ReadAsync(Patience.Token)).Message.Seq, "once"));
        await reader.SendAsync(Reply((await reader.Inbox.ReadAsync(Patience.Token)).Message));
        var orphaned = caller.CallAsync(Act(ending));
        await root.SendAsync(Verb(Kinds.PrincipalEnd, new { principal = ending }));
        var leaving = kernel.Attach(await Start(root));
        var cut = leaving.CallAsync(Act(reader.Principal, "task-5"));   // its own principal ends while it waits
        await root.SendAsync(Verb(Kinds.PrincipalEnd, new { principal = leaving.Principal }));
        var deadline = clock.Now.AddSeconds(30);
        var late = caller.CallAsync(Act(reader.Principal, "task-4") with { Deadline = deadline });
        await clock.UntilWaiting(deadline, Patience.Token);
        clock.Now = deadline;
        var words = (await Task.WhenAll(held, released, orphaned, cut, late).WaitAsync(Patience.Token)).Select(r => (r.Word, r.Reply is null));
        Assert.Equal([(Kinds.Refused, true), (null, false), (Kinds.Ended, true), (Kinds.Interrupted, true), (Kinds.TimedOut, true)], words);
        var about = await caller.Inbox.ReadAsync(Patience.Token);
        Assert.Equal(("done@1", (long?)act.Seq), (about.Message.Message.Kind, about.Message.Message.Cause));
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
        var answers = await Task.WhenAll(bodies.Select(body => caller.CallAsync(Act(reader.Principal) with { Body = body }))).WaitAsync(Patience.Token);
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
        var calls = subjects.Select(s => caller.CallAsync(Act(reader.Principal, s))).ToList();
        var held = new Stack<Taken>();
        foreach (var _ in subjects) held.Push((await reader.Take(await reader.Inbox.ReadAsync(Patience.Token)))!);
        while (held.TryPop(out var taken)) await reader.SendAsync(Reply(taken.Request, taken.Request.Message.Subject));
        Assert.Equal(subjects, (await Task.WhenAll(calls).WaitAsync(Patience.Token)).Select(r => r.Reply?.Message.Body));
    }

    [Fact]
    public async Task A_take_ended_by_its_deadline_or_its_callers_cancel_fires_the_readers_token_and_a_reply_written_first_wins()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry);
        var (_, caller, reader) = await Callers(kernel);
        var deadline = clock.Now.AddSeconds(30);
        var late = reader.CallAsync(Act(reader.Principal) with { Deadline = deadline });   // its own box: the take and the call each told
        var timed = await reader.Take(await reader.Inbox.ReadAsync(Patience.Token));
        await clock.UntilWaiting(deadline, Patience.Token);
        clock.Now = deadline;
        await Fired(timed!.Ended);
        Assert.Equal(Kinds.TimedOut, (await late.WaitAsync(Patience.Token)).Word);

        using var stop = new CancellationTokenSource();
        var withdrawn = caller.CallAsync(Act(reader.Principal, "task-2"), cancel: stop.Token);
        var taken = await reader.Take(await reader.Inbox.ReadAsync(Patience.Token));
        stop.Cancel();
        Assert.Equal(Kinds.Ended, (await withdrawn.WaitAsync(Patience.Token)).Word);
        await Fired(taken!.Ended);

        var sent = caller.CallAsync(Act(reader.Principal, "task-4"));
        var cut = await reader.Take(await reader.Inbox.ReadAsync(Patience.Token));
        await caller.SendAsync(Verb(Kinds.Cancel, new { seq = cut!.Request.Seq }));   // a cancel not the token's: the record's notice ends the call
        await Fired(cut.Ended);
        Assert.Equal(Kinds.Ended, (await sent.WaitAsync(Patience.Token)).Word);

        using var own = new CancellationTokenSource();
        var mine = reader.CallAsync(Act(reader.Principal, "task-5"), cancel: own.Token);   // its own box: two notices, the take served first
        var self = await reader.Take(await reader.Inbox.ReadAsync(Patience.Token));
        own.Cancel();
        await Fired(self!.Ended);
        Assert.Equal(Kinds.Ended, (await mine.WaitAsync(Patience.Token)).Word);

        using var after = new CancellationTokenSource();
        var answered = caller.CallAsync(Act(reader.Principal, "task-3"), cancel: after.Token);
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

    /// <summary>The record, refusing every write (and, when told, every read) while told to, as a full or vanished disk would, and counting the writes
    /// it refused.</summary>
    sealed class Refusing(IStore inner) : IStore
    {
        int refused;
        public bool Refuse, RefuseLoad, RefuseGet;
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
        }
        public Stored? Get(long seq) => RefuseGet ? throw new IOException("the disk is gone") : inner.Get(seq);
        public void Dispose() { }
    }
}
