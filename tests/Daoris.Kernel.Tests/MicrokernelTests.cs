using System.Text.Json.Nodes;
using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

public sealed class MicrokernelTests
{
    readonly FakeClock clock = new();

    static async Task<long> Start(Handle root) => (await root.SendAsync(Verb(Kinds.ConsumerOpen, new { }))).Made!.Value;

    /// <summary>The tester's handle, in the group `asks`, which reads `gate.ask`.</summary>
    static async Task<Handle> Root(Microkernel kernel)
    {
        var root = kernel.Attach(kernel.Members[0]);
        await Group(root, "asks", [Kinds.Ask], members: [root.Consumer]);
        return root;
    }

    /// <summary>The root makes a group (one that takes under a limit of one and the tests' lease, or one that watches) and joins each consumer given to it.</summary>
    static async Task Group(Handle root, string name, string[] kinds, bool watches = false, params long[] members)
    {
        var lease = (long)FakeClock.Lease.TotalMilliseconds;
        Assert.Equal(Verdict.Delivered, (await root.SendAsync(Verb(Kinds.GroupCreate, new { name, kinds, limit = 1, lease, watches }))).Verdict);
        foreach (var consumer in members)
            Assert.Equal(Verdict.Delivered, (await root.SendAsync(Verb(Kinds.GroupJoin, new { group = name, consumer }))).Verdict);
    }

    static Task<Sent> Allow(Handle root, string kind) => Register(root, Rule(Effect.Allow, kind));

    /// <summary>The root registers one rule, in a set of its own.</summary>
    static Task<Sent> Register(Handle root, Condition rule) => root.SendAsync(new Message(Kinds.ConditionRegister, "kernel")
    {
        Body = $$"""{"origin":"policy-{{rule.Effect}}-{{rule.Match.Kind}}","conditions":[{{Rules.ToJson(rule)}}]}""",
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

    static Message Answered(string body = "") => Done() with { Body = body };

    /// <summary>The next message the handle reads, taken.</summary>
    static async Task<Read> Next(Handle handle) => await handle.ReadAsync().WaitAsync(Patience.Token) ?? throw new InvalidOperationException("its reads ended");

    /// <summary>Nothing else is the handle's to read: a note about it sent now is the next it reads.</summary>
    static async Task Nothing(Handle root, Handle handle)
    {
        var marker = (await root.SendAsync(Note(handle.Consumer, "marker"))).Seq;
        Assert.Equal(marker, (await Next(handle)).Message.Seq);
    }

    static Task Fired(CancellationToken ended)
    {
        var fired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ended.Register(() => fired.TrySetResult());
        return fired.Task.WaitAsync(Patience.Token);
    }

    [Fact]
    public async Task A_message_is_read_by_its_reader_once_written()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var root = await Root(kernel);
        var (a, c) = (await Start(root), await Start(root));
        await Allow(root, "note@1");
        var handleA = kernel.Attach(a);
        var handleC = kernel.Attach(c);

        var sent = await handleA.SendAsync(Note(c) with { Body = "hello" });
        var got = await Next(handleC);
        Assert.Equal((sent.Seq, a, "hello", 1), (got.Message.Seq, got.Message.From, got.Message.Message.Body, got.Attempt));
        Assert.Equal(sent.Seq, store.Get(sent.Seq)!.Seq);   // written before it was read
    }

    [Fact]
    public async Task A_reader_reads_in_order_and_what_it_gives_back_is_read_again_when_it_said_and_not_before()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var root = await Root(kernel);
        var (a, c) = (await Start(root), await Start(root));
        await Allow(root, "note@1");
        var handleA = kernel.Attach(a);
        var handleC = kernel.Attach(c);

        foreach (var body in new[] { "first", "second", "third" })
            await handleA.SendAsync(Note(c) with { Body = body });
        var first = await Next(handleC);
        Assert.Equal(("first", "second", "third"), (first.Message.Message.Body, (await Next(handleC)).Message.Message.Body,
            (await Next(handleC)).Message.Message.Body));   // in order; how to work through them is the reader's

        var back = clock.Now.AddSeconds(30);   // within the kernel's one-minute nap, so its timer is set for exactly this time
        await handleC.GiveBack(first.Receipt, back);
        var newer = await handleA.SendAsync(Note(c, "task-2"));
        Assert.Equal(newer.Seq, (await Next(handleC)).Message.Seq);   // given back until its time: a newer message is read first
        await clock.UntilWaiting(back, Patience.Token);
        var again = handleC.ReadAsync();
        clock.Now = back;
        var read = await again.WaitAsync(Patience.Token);
        Assert.Equal(("first", 2), (read!.Message.Message.Body, read.Attempt));
    }

    [Fact]
    public async Task An_ask_read_by_the_tester_says_what_it_asks_and_an_always_naming_a_rule_it_asked_releases_the_message()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var root = await Root(kernel);
        var (a, c) = (await Start(root), await Start(root));
        var asked = (await Register(root, Rule(Effect.Ask, "note@1"))).Made!.Value;
        var handleA = kernel.Attach(a);
        var handleC = kernel.Attach(c);

        Assert.Equal(Verdict.Held, (await handleA.SendAsync(Note(c))).Verdict);
        var ask = await Next(root);
        var body = JsonNode.Parse(ask.Message.Message.Body)!;
        string Ids(string name) => string.Join(",", body[name]?.AsArray().Select(n => n!.GetValue<long>()) ?? []);
        Assert.Equal((Kinds.Ask, $"{asked}", $"{a}", $"{a}"), (ask.Message.Message.Kind, Ids("rules"), Ids("levels"), Ids("lacking")));   // the rule, where it stood, and the level no rule allowed
        Assert.Equal(Verdict.Delivered, (await root.Acknowledge(ask.Receipt, Said("always", Rule(Effect.Allow, "note@1") with { Answers = asked }))).Verdict);
        Assert.Equal("note@1", (await Next(handleC)).Message.Message.Kind);
        Assert.Equal(Kinds.Released, (await Next(handleA)).Message.Message.Kind);
    }

    [Fact]
    public async Task A_groups_work_taken_and_not_acknowledged_is_read_again_by_its_next_member_after_a_restart_under_a_new_receipt()
    {
        var path = Path.Combine(Path.GetTempPath(), $"daoris-kernel-{Guid.NewGuid():N}.db");
        try
        {
            long seq, first;
            async Task<(Handle Root, Handle Member)> Run(Microkernel kernel)   // each run's member of the group its work waits in, declared again
            {
                var root = await Root(kernel);
                var member = kernel.Attach(await Start(root));
                await Group(root, "scheduler", ["work.*"], members: [member.Consumer]);
                return (root, member);
            }
            using (var store = new SqliteStore(path))
            {
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
                var (root, member) = await Run(kernel);
                var sent = await root.SendAsync(Broadcast("work.run@1"));
                Assert.Equal(Verdict.Delivered, sent.Verdict);
                var taken = await Next(member);   // taken, never acknowledged
                (seq, first) = (taken.Message.Seq, taken.Receipt);
            }
            using (var store = new SqliteStore(path))
            {
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
                var again = await Next((await Run(kernel)).Member);
                Assert.Equal((seq, 2), (again.Message.Seq, again.Attempt));
                Assert.True(again.Receipt > first, $"receipt {again.Receipt} after {first}");   // a take id is never one an earlier run issued
            }
        }
        finally
        {
            foreach (var f in new[] { path, path + "-wal", path + "-shm" }) File.Delete(f);
        }
    }

    [Fact]
    public async Task After_a_restart_a_take_left_in_the_record_is_interrupted_and_announced_and_work_never_taken_is_read_under_a_new_receipt()
    {
        var path = Path.Combine(Path.GetTempPath(), $"daoris-kernel-{Guid.NewGuid():N}.db");
        try
        {
            long taken, left, first;
            async Task<(Handle Root, Handle Member)> Run(Microkernel kernel)   // each run's member of the group its work waits in, declared again
            {
                var root = await Root(kernel);
                var member = kernel.Attach(await Start(root));
                await Group(root, "scheduler", ["work.*"], members: [member.Consumer]);
                return (root, member);
            }
            using (var store = new SqliteStore(path))
            {
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
                var (root, member) = await Run(kernel);
                (taken, left) = ((await root.SendAsync(Broadcast("work.run@1"))).Seq, (await root.SendAsync(Broadcast("work.run@1", "task-2"))).Seq);
                first = (await Next(member)).Receipt;   // taken, never acknowledged; the group's limit of one leaves the other untaken
            }
            using (var store = new SqliteStore(path))
            {
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
                var next = await Next((await Run(kernel)).Member);
                Assert.Equal((left, 1), (next.Message.Seq, next.Attempt));   // the one taken is never read again
                Assert.True(next.Receipt > first, $"receipt {next.Receipt} after {first}");   // a take id is never one an earlier run issued
                var told = Enumerable.Range(1, (int)store.Load().LastSeq).Select(i => store.Get(i)!.Message).Single(m => m.Kind == Kinds.Interrupted);
                Assert.Equal(((long?)null, (long?)taken, "scheduler"), (told.About, told.Re, (told.Attrs["group"] as Value.Text)?.V));
            }
        }
        finally
        {
            foreach (var f in new[] { path, path + "-wal", path + "-shm" }) File.Delete(f);
        }
    }

    [Fact]
    public async Task A_live_object_needs_exactly_one_possible_reader_and_a_watching_group_is_never_one()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var root = await Root(kernel);
        var (files, patroller) = (kernel.Attach(await Start(root)), kernel.Attach(await Start(root)));
        await Group(root, "files", ["write@*"], members: [files.Consumer]);
        await Group(root, "patrol", ["write@*"], watches: true, members: [patroller.Consumer]);
        var (one, two) = (new Probe(), new Probe());
        Assert.Equal(Verdict.Delivered, (await root.SendAsync(Broadcast("write@1"), one)).Verdict);
        Assert.Null((await Next(patroller)).Attachment);   // the watching group's read, first, brings nothing and leaves the taking group's row
        Assert.Same(one, (await Next(files)).Attachment);   // one taking group reads it: its member's take brings it
        await Group(root, "copies", ["write@*"]);
        Assert.Equal(Verdict.Denied, (await root.SendAsync(Broadcast("write@1", "task-2"), two)).Verdict);   // two taking groups: refused
        Assert.Equal((0, 1), (one.Times, two.Times));
    }

    [Fact]
    public async Task An_attach_names_the_one_live_unattached_consumer_and_the_next_handle_reads_only_what_the_last_left_unacknowledged()
    {
        using var store = new SqliteStore(":memory:");
        long last;
        await using (var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease))
        {
            var root = await Root(kernel);
            var (c, ended) = (await Start(root), await Start(root));
            await root.SendAsync(Verb(Kinds.ConsumerEnd, new { consumer = ended }));
            var first = kernel.Attach(c);
            foreach (var refused in new[] { c, ended, ended + 1 })   // attached already, ended, never issued
                Assert.Throws<InvalidOperationException>(() => kernel.Attach(refused));
            await root.SendAsync(Note(c));
            var left = (await root.SendAsync(Note(c, "task-2"))).Seq;
            await first.Acknowledge((await Next(first)).Receipt);
            Assert.Equal(left, (await Next(first)).Message.Seq);
            await first.DisposeAsync();   // detached: the next handle reads what it left unacknowledged, and only that, in order
            Assert.Equal(left, (await Next(kernel.Attach(c))).Message.Seq);
            last = c;
        }
        await using var again = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        Assert.Throws<InvalidOperationException>(() => again.Attach(last));   // the last run's, ended by this open
    }

    [Fact]
    public async Task A_disposed_handle_does_nothing_its_reads_end_and_it_never_touches_its_successors_take()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (_, caller, reader) = await Callers(kernel);
        var note = await caller.SendAsync(About(reader.Consumer, "done@1"));
        var d = await Next(reader);
        await reader.DisposeAsync();
        var next = kernel.Attach(reader.Consumer);
        var taken = await Next(next);
        Assert.Equal((note.Seq, 2), (taken.Message.Seq, taken.Attempt));   // read again by the next handle
        var carried = new Probe();
        foreach (var late in new Func<Task>[] { () => reader.GiveBack(d.Receipt, clock.Now), () => reader.Acknowledge(d.Receipt), () => reader.Renew(d.Receipt),
            () => reader.SendAsync(About(caller.Consumer, "done@1"), carried), () => reader.CallAsync(Act(reader.Consumer, "task-2")) })
            await Assert.ThrowsAsync<ObjectDisposedException>(late);
        Assert.Null(await reader.ReadAsync());
        var last = store.Load().LastSeq;
        await Assert.ThrowsAsync<ObjectDisposedException>(() => kernel.Run(reader, new Command.Send(reader.Consumer, About(caller.Consumer, "done@1"))));   // past its check as it detached: the loop drops it
        Assert.Equal((1, last), (carried.Times, store.Load().LastSeq));
        Assert.Equal(Verdict.Delivered, (await next.Acknowledge(taken.Receipt)).Verdict);   // still the successor's take
    }

    [Fact]
    public async Task A_handle_that_attaches_while_the_last_one_leaves_keeps_its_own_takes_and_calls()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (root, caller, reader) = await Callers(kernel);
        await root.SendAsync(Note(reader.Consumer));
        var leaving = Task.Run(() => reader.DisposeAsync().AsTask());
        var patience = Patience.Token;
        Handle? next = null;
        while (next is null)   // attached the moment the consumer's slot is free, while the last handle may still be leaving
            try { next = kernel.Attach(reader.Consumer); }
            catch (InvalidOperationException) when (!patience.IsCancellationRequested) { }
        var taken = await Next(next);
        var call = next.CallAsync(Act(caller.Consumer));
        await leaving;
        var act = await Next(caller);   // read once the last handle's leave was stepped, and its cut with it
        Assert.Equal(Verdict.Delivered, (await next.Acknowledge(taken.Receipt)).Verdict);   // its own take, not cut with the last handle's
        await caller.Acknowledge(act.Receipt, Answered("mine"));
        Assert.Equal("mine", (await call.WaitAsync(Patience.Token)).Reply?.Message.Body);   // and its own call
    }

    [Fact]
    public async Task An_answer_to_a_call_whose_handle_detached_is_its_consumers_next_handle_to_read()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (root, caller, reader) = await Callers(kernel);
        var call = caller.CallAsync(Act(reader.Consumer));
        var act = await Next(reader);
        await caller.DisposeAsync();
        Assert.Equal(Kinds.Interrupted, (await call.WaitAsync(Patience.Token)).Word);
        var answer = await reader.Acknowledge(act.Receipt, Answered("after"));
        await root.SendAsync(Note(caller.Consumer, "marker"));
        Assert.Equal(answer.Seq, (await Next(kernel.Attach(caller.Consumer))).Message.Seq);   // no call takes it: read before what came after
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
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
                var root = await Root(kernel);
                long doer;
                (asker, doer) = (await Start(root), await Start(root));
                await Allow(root, "act@1");
                var from = kernel.Attach(asker);
                var handle = kernel.Attach(doer);
                var left = from.CallAsync(Act(doer));
                await Next(handle);
                await handle.DisposeAsync();   // the doer's handle goes with its act unfinished, the doer live
                Assert.Equal(Kinds.Interrupted, (await left.WaitAsync(Patience.Token)).Word);   // it may have started: no one else takes it
                var again = kernel.Attach(doer);
                seq = (await from.SendAsync(Act(doer, "task-2"))).Seq;
                Assert.Equal(seq, (await Next(again)).Message.Seq);   // the one interrupted is not read again
            }
            using (var store = new SqliteStore(path))
            {
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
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
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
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
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (root, caller, reader) = await Callers(kernel);
        var call = caller.CallAsync(Act(reader.Consumer));
        var act = await Next(reader);
        store.Refuse = true;
        var (back, ghost) = (reader.GiveBack(act.Receipt, clock.Now), root.SendAsync(Note(reader.Consumer, "task-2")));   // a message about the reader in a batch undone
        await Assert.ThrowsAsync<IOException>(() => back);
        await Assert.ThrowsAsync<IOException>(() => ghost);
        store.Refuse = false;
        await reader.Acknowledge(act.Receipt, Answered("done"));   // the take, in memory only, was not lost with the batch undone
        Assert.Equal("done", (await call.WaitAsync(Patience.Token)).Reply?.Message.Body);
        await Nothing(root, reader);   // no row of the undone message stayed to be read
    }

    [Fact]
    public async Task A_take_cut_as_its_handle_detaches_is_cut_again_until_the_record_takes_a_batch()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (root, caller, _) = await Callers(kernel);
        var doer = kernel.Attach(await Start(root));
        var cut = caller.CallAsync(Act(doer.Consumer));
        await Next(doer);
        store.Refuse = true;
        await doer.DisposeAsync();
        await clock.UntilWaiting(clock.Now + FakeClock.Retry, Patience.Token);   // the cut's batch refused: tried again a retry span on
        store.Refuse = false;
        clock.Now += FakeClock.Retry;
        Assert.Equal(Kinds.Interrupted, (await cut.WaitAsync(Patience.Token)).Word);
    }

    [Fact]
    public async Task A_tick_the_record_refuses_is_tried_once_each_retry_span_while_a_send_is_tried_at_once()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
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
        Assert.Equal(timer.Seq, (await Next(handle)).Message.Seq);
        var soon = clock.Now + FakeClock.Retry / 5;   // inside the span: the batch written ended the wait
        var next = await root.SendAsync(Note(c, "task-3") with { Due = soon });
        await clock.UntilWaiting(soon, Patience.Token);
        clock.Now = soon;
        Assert.Equal(next.Seq, (await Next(handle)).Message.Seq);
        Assert.Throws<ArgumentOutOfRangeException>(() => Microkernel.Open(inner, clock, Bench.Charter, TimeSpan.Zero, FakeClock.Lease));
        Assert.Throws<ArgumentOutOfRangeException>(() => Microkernel.Open(inner, clock, Bench.Charter, FakeClock.Retry, TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => Microkernel.Open(inner, TimeProvider.System, Bench.Charter, TimeSpan.MaxValue, FakeClock.Lease));   // past the system's timer
    }

    [Fact]
    public async Task A_kernel_whose_record_cannot_be_read_back_stops_and_every_send_learns_it()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var root = await Root(kernel);
        store.Refuse = store.RefuseLoad = true;
        await Assert.ThrowsAsync<IOException>(() => Start(root).WaitAsync(Patience.Token));
        store.Refuse = store.RefuseLoad = false;
        var stopped = await Assert.ThrowsAsync<InvalidOperationException>(() => Start(root).WaitAsync(Patience.Token));
        Assert.Contains("stopped", stopped.Message);
    }

    [Fact]
    public async Task A_kernel_that_cannot_read_back_what_a_read_took_stops_and_every_send_learns_it()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var root = await Root(kernel);
        var c = await Start(root);
        var reading = kernel.Attach(c).ReadAsync();
        store.RefuseGet = true;
        await root.SendAsync(Note(c));   // written, then its read cannot read it back: the kernel stops, and every read ends
        Assert.Null(await reading.WaitAsync(Patience.Token));
        var stopped = await Assert.ThrowsAsync<InvalidOperationException>(() => Start(root).WaitAsync(Patience.Token));
        Assert.Contains("stopped", stopped.Message);
    }

    [Fact]
    public async Task A_handle_reads_in_read_position_order_across_its_groups_and_what_is_about_it()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var root = await Root(kernel);
        var c = await Start(root);
        await Allow(root, "note@1");
        await Group(root, "team", ["note@*"], members: [c]);
        var older = (await root.SendAsync(Broadcast("note@1", "t"))).Seq;
        var newer = (await root.SendAsync(Note(c))).Seq;
        var handle = kernel.Attach(c);
        Assert.Equal((older, newer), ((await Next(handle)).Message.Seq, (await Next(handle)).Message.Seq));
    }

    [Fact]
    public async Task An_attachment_stays_the_kernels_until_its_reader_takes_it_comes_back_with_a_give_back_and_is_the_readers_once_taken()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var root = await Root(kernel);
        var (a, c) = (await Start(root), await Start(root));
        await Allow(root, "write@1");
        await Group(root, "files", ["write@*"], members: [c]);
        var (handleA, handleC, bytes, again) = (kernel.Attach(a), kernel.Attach(c), new Probe(), new Probe());
        await handleA.SendAsync(Broadcast("write@1") with { Request = true, Deadline = clock.Now.AddHours(1) }, bytes);
        store.Refuse = true;
        var got = handleC.ReadAsync();
        await clock.UntilWaiting(clock.Now + FakeClock.Retry, Patience.Token);   // its take refused, the read waits on
        store.Refuse = false;
        clock.Now += FakeClock.Retry;
        var first = (await got.WaitAsync(Patience.Token))!;
        Assert.Same(bytes, first.Attachment);   // still the kernel's to hand
        await handleC.GiveBack(first.Receipt, clock.Now);
        Assert.Same(bytes, (await Next(handleC)).Attachment);   // given back, the kernel's again: the next take brings it
        var note = Broadcast("write@1", "task-2") with { Key = "k" };
        Assert.Equal((await handleA.SendAsync(note)).Seq, (await handleA.SendAsync(note with { Subject = "task-3" }, again)).Seq);
        Assert.Equal(1, again.Times);   // a resend is the first send, and brings nothing to it
        await kernel.DisposeAsync();
        Assert.Equal(0, bytes.Times);
    }

    [Fact]
    public async Task An_attachment_whose_message_ends_before_its_reader_takes_it_is_disposed_once()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var root = await Root(kernel);
        var c = await Start(root);
        var handleC = kernel.Attach(c);
        var (lost, late, left) = (new Probe(throws: true), new Probe(), new Probe());
        await root.SendAsync(Broadcast("write@1"), lost).WaitAsync(Patience.Token);   // no group reads it: no one could take what goes beside it
        Assert.Equal(1, lost.Times);
        var shapeless = new Probe();
        Assert.Equal(Verdict.Denied, (await root.SendAsync(new Message("write@1", null!), shapeless).WaitAsync(Patience.Token)).Verdict);
        Assert.Equal(1, shapeless.Times);
        var deadline = clock.Now.AddSeconds(30);
        await root.SendAsync(About(c, "write@1", "task-2") with { Request = true, Deadline = deadline }, late).WaitAsync(Patience.Token);
        await root.SendAsync(About(c, "write@1", "task-3"), left);
        await clock.UntilWaiting(deadline, Patience.Token);
        clock.Now = deadline;
        await late.Gone.WaitAsync(Patience.Token);   // never taken by its deadline
        Assert.Same(left, (await Next(handleC)).Attachment);   // the note's, its reader's from its take
        await kernel.DisposeAsync();
        Assert.Equal([1, 1, 1, 0], new[] { lost, shapeless, late, left }.Select(p => p.Times));
    }

    [Fact]
    public async Task A_give_back_that_comes_due_while_its_batch_is_written_is_read_at_once()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var root = await Root(kernel);
        var handle = kernel.Attach(await Start(root));
        await root.SendAsync(Note(handle.Consumer));
        var taken = await Next(handle);
        var again = handle.ReadAsync();   // waits: nothing else is its to read
        var (shapeless, go) = (new Message(null!, "shapeless"), new ManualResetEventSlim());
        var stall = new Probe(then: () => go.Wait(Patience.Token));
        _ = root.SendAsync(shapeless, stall);   // refused: what it carried is dropped on the loop once its batch is in, and holds the loop there
        await stall.Gone.WaitAsync(Patience.Token);
        var at = clock.Now.AddSeconds(30);
        _ = handle.GiveBack(taken.Receipt, at);   // the give-back and a send whose drop brings its time, in one batch: due once that batch is written
        _ = root.SendAsync(shapeless, new Probe(then: () => clock.Now = at));
        go.Set();
        Assert.Equal(taken.Message.Seq, (await again.WaitAsync(Patience.Token))!.Message.Seq);   // read at its time, never left for the loop's nap
    }

    [Fact]
    public async Task A_call_returns_its_own_answer_or_the_kernels_word_and_nothing_of_it_is_the_callers_to_read()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (root, caller, reader) = await Callers(kernel);
        var (ending, other) = (await Start(root), kernel.Attach(await Start(root)));
        var call = caller.CallAsync(Act(reader.Consumer));
        var act = await Next(reader);
        await other.SendAsync(Answered() with { About = caller.Consumer, Re = act.Message.Seq });   // about it, re the request, and no answer: the caller's to read
        var replied = await reader.Acknowledge(act.Receipt, Answered("mine"));
        var answer = await call.WaitAsync(Patience.Token);
        Assert.Equal((act.Message.Seq, replied.Seq, (string?)null), (answer.Seq, answer.Reply?.Seq, answer.Word));

        var refused = await caller.CallAsync(Act(reader.Consumer) with { Deadline = clock.Now });
        Assert.Equal((Kinds.Refused, "a request carries a deadline still to come"), (refused.Word, refused.Reason));
        var verb = await caller.CallAsync(Verb(Kinds.Withdraw, new { seq = act.Message.Seq }) with
        {
            Request = true, Deadline = clock.Now.AddHours(2), Due = clock.Now.AddHours(1),
        }).WaitAsync(Patience.Token);   // a verb opens no request: scheduled, it answers at once
        Assert.Null(verb.Word);
        var held = caller.CallAsync(Act(reader.Consumer, "task-2") with { Kind = "held@1" });
        await root.Acknowledge((await Next(root)).Receipt, Said("refuse"));
        var released = caller.CallAsync(Act(reader.Consumer, "task-3") with { Kind = "held@1" });
        await root.Acknowledge((await Next(root)).Receipt, Said("once"));
        await reader.Acknowledge((await Next(reader)).Receipt, Answered());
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
        var about = await Next(caller);
        Assert.Equal(("done@1", (long?)act.Message.Seq), (about.Message.Message.Kind, about.Message.Message.Re));
        await Nothing(root, caller);
    }

    [Fact]
    public async Task A_thousand_calls_to_an_echo_reader_each_return_their_own_answer()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (_, caller, reader) = await Callers(kernel);
        var echo = Task.Run(async () =>
        {
            while (await reader.ReadAsync() is { } d) await reader.Acknowledge(d.Receipt, Answered(d.Message.Message.Body));
        });
        var bodies = Enumerable.Range(0, 1000).Select(i => $"{i}").ToList();
        var answers = await Task.WhenAll(bodies.Select(body => caller.CallAsync(Act(reader.Consumer) with { Body = body }))).WaitAsync(Patience.Token);
        Assert.Equal(bodies, answers.Select(r => r.Reply?.Message.Body));
        await reader.DisposeAsync();
        await echo.WaitAsync(Patience.Token);
    }

    [Fact]
    public async Task A_reader_holding_three_takes_answers_them_backwards_and_each_call_gets_its_own()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (_, caller, reader) = await Callers(kernel);
        string[] subjects = ["one", "two", "three"];
        var calls = subjects.Select(s => caller.CallAsync(Act(reader.Consumer, s))).ToList();
        var held = new Stack<Read>();
        foreach (var _ in subjects) held.Push(await Next(reader));
        while (held.TryPop(out var taken)) await reader.Acknowledge(taken.Receipt, Answered(taken.Message.Message.Subject));
        Assert.Equal(subjects, (await Task.WhenAll(calls).WaitAsync(Patience.Token)).Select(r => r.Reply?.Message.Body));
    }

    [Fact]
    public async Task A_call_on_a_taken_request_waits_past_its_deadline_for_the_answer()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (_, caller, reader) = await Callers(kernel);
        var deadline = clock.Now.AddSeconds(30);
        var taken = caller.CallAsync(Act(reader.Consumer) with { Deadline = deadline });
        var act = await Next(reader);
        var untaken = caller.CallAsync(Act(reader.Consumer, "task-2") with { Deadline = deadline });
        await reader.GiveBack((await Next(reader)).Receipt, deadline.AddMinutes(1));   // untaken again, its deadline holding
        await clock.UntilWaiting(deadline, Patience.Token);
        clock.Now = deadline;
        Assert.Equal(Kinds.TimedOut, (await untaken.WaitAsync(Patience.Token)).Word);   // nobody took it by its deadline
        Assert.False(taken.IsCompleted);
        Assert.False(act.Ended.IsCancellationRequested);
        Assert.Equal(Verdict.Delivered, (await reader.Acknowledge(act.Receipt, Answered("taken"))).Verdict);
        Assert.Equal("taken", (await taken.WaitAsync(Patience.Token)).Reply?.Message.Body);
    }

    [Fact]
    public async Task A_take_ended_by_its_callers_withdrawal_fires_the_readers_token_and_an_answer_written_first_wins()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (root, caller, reader) = await Callers(kernel);
        using var stop = new CancellationTokenSource();
        var withdrawn = caller.CallAsync(Act(reader.Consumer, "task-2"), cancel: stop.Token);
        var taken = await Next(reader);
        stop.Cancel();
        Assert.Equal(Kinds.Ended, (await withdrawn.WaitAsync(Patience.Token)).Word);
        await Fired(taken.Ended);

        var sent = caller.CallAsync(Act(reader.Consumer, "task-4"));
        var cut = await Next(reader);
        await caller.SendAsync(Verb(Kinds.Withdraw, new { seq = cut.Message.Seq }));   // a withdrawal not the token's: the record's notice ends the call
        await Fired(cut.Ended);
        Assert.Equal(Kinds.Ended, (await sent.WaitAsync(Patience.Token)).Word);

        using var own = new CancellationTokenSource();
        var mine = reader.CallAsync(Act(reader.Consumer, "task-5"), cancel: own.Token);   // about itself: two notices, the take served first
        var self = await Next(reader);
        own.Cancel();
        await Fired(self.Ended);
        Assert.Equal(Kinds.Ended, (await mine.WaitAsync(Patience.Token)).Word);

        using var after = new CancellationTokenSource();
        var answered = caller.CallAsync(Act(reader.Consumer, "task-3"), cancel: after.Token);
        var kept = await Next(reader);
        await reader.Acknowledge(kept.Receipt, Answered("first"));
        after.Cancel();
        Assert.Equal("first", (await answered.WaitAsync(Patience.Token)).Reply?.Message.Body);
        Assert.False(kept.Ended.IsCancellationRequested);
        await Nothing(root, reader);   // the notices that ended its takes were the kernel's to read
    }

    /// <summary>What a sender attaches, counting its disposals, and doing what it is given as it is disposed (on the kernel's loop, where the kernel drops it).</summary>
    sealed class Probe(bool throws = false, Action? then = null) : IDisposable
    {
        readonly TaskCompletionSource gone = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int times;
        public Task Gone => gone.Task;
        public int Times => Volatile.Read(ref times);

        public void Dispose()
        {
            Interlocked.Increment(ref times);
            gone.TrySetResult();
            then?.Invoke();
            if (throws) throw new IOException("the disk is full");
        }
    }

    /// <summary>The record, refusing every write (and, when told, every read) while told to, as a full or vanished disk would, counting the writes it
    /// refused.</summary>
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
