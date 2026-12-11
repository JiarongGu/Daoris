using System.Collections.Immutable;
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

    [Fact]
    public async Task A_message_reaches_its_readers_seat_once_written_and_is_settled_there()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter);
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
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter);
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
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter);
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
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter);
                var root = kernel.Attach(kernel.Member("owner"));
                service = await Start(root, "scheduler");
                var seat = kernel.Attach(service);
                seq = (await root.SendAsync(new Message("note@1", Boxes.Of(service), "task-1"))).Seq;
                Assert.Equal(seq, (await seat.Inbox.ReadAsync(Patience.Token)).Message.Seq);   // handed over, never settled
            }
            using (var store = new SqliteStore(path))
            {
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter);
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
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter);
                var root = kernel.Attach(kernel.Member("owner"));
                long doer;
                (asker, doer) = (await Start(root, "asker"), await Start(root, "doer"));
                await Allow(root, "act@1");
                var from = kernel.Attach(asker);
                var seat = kernel.Attach(doer);
                seq = (await from.SendAsync(new Message("act@1", Boxes.Of(doer), "task-1") { Request = true, Deadline = clock.Now.AddHours(1) })).Seq;
                Assert.Equal(Verdict.Delivered, (await seat.Begin(await seat.Inbox.ReadAsync(Patience.Token))).Verdict);
                await seat.DisposeAsync();   // the doer's seat goes with its act unfinished
                var again = kernel.Attach(doer);
                var marker = (await from.SendAsync(new Message("act@1", Boxes.Of(doer), "task-1b") { Request = true, Deadline = clock.Now.AddHours(1) })).Seq;
                Assert.Equal(marker, (await again.Inbox.ReadAsync(Patience.Token)).Message.Seq);   // the taken act is not handed out again
            }
            using (var store = new SqliteStore(path))
            {
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter);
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
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter);
        var root = kernel.Attach(kernel.Member("owner"));
        store.Refuse = true;
        await Assert.ThrowsAsync<IOException>(() => Start(root));
        store.Refuse = false;
        var id = await Start(root);
        Assert.Equal(2, id);   // the owner is 1; the refused start minted nothing that stayed
    }

    [Fact]
    public async Task A_kernel_whose_record_cannot_be_read_back_stops_and_every_send_learns_it()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter);
        var root = kernel.Attach(kernel.Member("owner"));
        store.Refuse = store.RefuseLoad = true;
        await Assert.ThrowsAsync<IOException>(() => Start(root).WaitAsync(Patience.Token));
        store.Refuse = store.RefuseLoad = false;
        var stopped = await Assert.ThrowsAsync<InvalidOperationException>(() => Start(root).WaitAsync(Patience.Token));
        Assert.Contains("stopped", stopped.Message);
    }

    [Fact]
    public async Task A_confidential_body_reaches_only_the_readers_it_names()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter);
        var owner = kernel.Member("owner");
        var root = kernel.Attach(owner);
        var (a, c) = (await Start(root), await Start(root));
        await Allow(root, "token@1");
        await root.SendAsync(Verb(Kinds.AddressBind, new { name = "window", holder = Boxes.Of(owner), observes = new { kind = "token@*" } }));
        var seatC = kernel.Attach(c);
        await kernel.Attach(a).SendAsync(new Message("token@1", Boxes.Of(c), "s") { Body = "sk-xyz", Access = ImmutableArray.Create(Boxes.Of(c)) });
        Assert.Equal("sk-xyz", (await seatC.Inbox.ReadAsync(Patience.Token)).Message.Message.Body);
        var seen = await root.Inbox.ReadAsync(Patience.Token);
        Assert.Equal(("window", ""), (seen.Reader, seen.Message.Message.Body));   // the observer gets the envelope, never the body
    }

    [Fact]
    public async Task A_kernel_that_cannot_read_what_it_owes_stops_and_every_send_learns_it()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter);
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
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter);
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
    public async Task An_attachment_goes_with_its_message_to_that_reader_alone_and_is_theirs_once_taken()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter);
        var owner = kernel.Member("owner");
        var root = kernel.Attach(owner);
        var (a, c) = (await Start(root), await Start(root));
        await Allow(root, "write@1");
        await root.SendAsync(Verb(Kinds.AddressBind, new { name = "window", holder = Boxes.Of(owner), observes = new { kind = "write@*" } }));
        var (seatA, seatC, bytes, again) = (kernel.Attach(a), kernel.Attach(c), new Probe(), new Probe());
        await seatA.SendAsync(new Message("write@1", Boxes.Of(c), "task-1") { Request = true, Deadline = clock.Now.AddHours(1) }, bytes);
        var got = await seatC.Inbox.ReadAsync(Patience.Token);
        Assert.Same(bytes, got.Attachment);
        var seen = await root.Inbox.ReadAsync(Patience.Token);
        Assert.Equal(("window", null), (seen.Reader, seen.Attachment));
        await seatC.GiveBack(got);
        got = await seatC.Inbox.ReadAsync(Patience.Token);
        Assert.Same(bytes, got.Attachment);
        Assert.Equal(Verdict.Delivered, (await seatC.Begin(got)).Verdict);
        var note = new Message("write@1", Boxes.Of(c), "task-2") { Key = "k" };
        Assert.Equal((await seatA.SendAsync(note)).Seq, (await seatA.SendAsync(note with { To = "window" }, again)).Seq);
        Assert.True(again.Disposed);   // a resend is the first send, and brings nothing to it
        await kernel.DisposeAsync();
        Assert.False(bytes.Disposed);
    }

    [Fact]
    public async Task An_attachment_whose_message_ends_before_its_reader_takes_it_is_disposed()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter);
        var root = kernel.Attach(kernel.Member("owner"));
        var c = await Start(root);
        var seatC = kernel.Attach(c);
        var (lost, late, left) = (new Probe(throws: true), new Probe(), new Probe());
        await root.SendAsync(new Message("write@1", "nowhere", "task-1"), lost).WaitAsync(Patience.Token);
        Assert.True(lost.Disposed);
        var shapeless = new Probe();
        Assert.Equal(Verdict.Denied, (await root.SendAsync(new Message("write@1", null!, "task-0"), shapeless).WaitAsync(Patience.Token)).Verdict);
        Assert.True(shapeless.Disposed);
        var deadline = clock.Now.AddSeconds(30);
        await root.SendAsync(new Message("write@1", Boxes.Of(c), "task-2") { Request = true, Deadline = deadline }, late).WaitAsync(Patience.Token);
        await root.SendAsync(new Message("write@1", Boxes.Of(c), "task-3"), left);
        await clock.UntilWaiting(deadline, Patience.Token);
        clock.Now = deadline;
        await late.Gone.WaitAsync(Patience.Token);   // handed to its reader, never taken
        await seatC.Inbox.ReadAsync(Patience.Token);
        Assert.Equal(Verdict.Denied, (await seatC.Begin(await seatC.Inbox.ReadAsync(Patience.Token))).Verdict);   // a note is never taken
        Assert.False(left.Disposed);
        await kernel.DisposeAsync();
        Assert.True(left.Disposed);
    }

    sealed class Probe(bool throws = false) : IDisposable
    {
        readonly TaskCompletionSource gone = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Gone => gone.Task;
        public bool Disposed => gone.Task.IsCompleted;

        public void Dispose()
        {
            gone.TrySetResult();
            if (throws) throw new IOException("the disk is full");
        }
    }

    /// <summary>The record, refusing every write (and, when told, every read) while told to, as a full or vanished disk would.</summary>
    sealed class Refusing(IStore inner) : IStore
    {
        public bool Refuse, RefuseLoad, RefuseGet;
        public Loaded Load() => RefuseLoad ? throw new IOException("the disk is gone") : inner.Load();
        public void Commit(Changes changes)
        {
            if (Refuse) throw new IOException("the disk is full");
            inner.Commit(changes);
        }
        public Stored? Get(long seq) => RefuseGet ? throw new IOException("the disk is gone") : inner.Get(seq);
        public void Dispose() { }
    }
}
