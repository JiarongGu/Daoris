using Microsoft.Data.Sqlite;
using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

public sealed class MicrokernelTests
{
    readonly FakeClock clock = new();

    static async Task<long> Start(Handle tester) => (await tester.SendAsync(Verb(Kinds.ConsumerOpen, new { }))).Made!.Value;

    /// <summary>The tester's handle, in the group `asks`, which reads `gate.ask`.</summary>
    static async Task<Handle> Tester(Microkernel kernel)
    {
        var tester = kernel.Attach(kernel.Members[0]);
        await Group(tester, "asks", [Kinds.Ask], members: [tester.Consumer]);
        return tester;
    }

    /// <summary>The tester makes a group (one that takes under a limit of one and the tests' lease, or one that watches) and joins each consumer given to it.</summary>
    static async Task Group(Handle tester, string name, string[] kinds, bool watches = false, params long[] members)
    {
        var lease = (long)FakeClock.Lease.TotalMilliseconds;
        Assert.Equal(Verdict.Admitted, (await tester.SendAsync(Verb(Kinds.GroupCreate, new { name, kinds, limit = 1, lease, watches }))).Verdict);
        foreach (var consumer in members)
            Assert.Equal(Verdict.Admitted, (await tester.SendAsync(Verb(Kinds.GroupJoin, new { group = name, consumer }))).Verdict);
    }

    static Task<Sent> Allow(Handle tester, string kind) => Register(tester, Rule(Effect.Allow, kind));

    /// <summary>The tester registers one rule, in a set of its own.</summary>
    static Task<Sent> Register(Handle tester, Condition rule) => tester.SendAsync(Registration(rule));

    static Message Registration(Condition rule) => new(Kinds.ConditionRegister, "kernel")
    {
        Body = $$"""{"origin":"policy-{{rule.Effect}}-{{rule.Match.Kind}}","conditions":[{{Rules.ToJson(rule)}}]}""",
    };

    /// <summary>The tester's handle, a caller's and a reader's, with act@1, done@1 and a consumer's own withdrawal allowed.</summary>
    static async Task<(Handle Tester, Handle Caller, Handle Reader)> Callers(Microkernel kernel)
    {
        var tester = await Tester(kernel);
        var (a, c) = (await Start(tester), await Start(tester));
        foreach (var kind in new[] { "act@1", "done@1", Kinds.Withdraw }) await Allow(tester, kind);
        return (tester, kernel.Attach(a), kernel.Attach(c));
    }

    Message Act(long about, string subject = "task-1") => About(about, "act@1", subject) with { Request = true, Deadline = clock.Now.AddHours(1) };

    static Message Note(long about, string subject = "task-1") => About(about, "note@1", subject);

    static Message Answered(string body = "") => Done() with { Body = body };

    /// <summary>The next message the handle reads, taken.</summary>
    static async Task<Read> Next(Handle handle) => await handle.ReadAsync().WaitAsync(Patience.Token) ?? throw new InvalidOperationException("its reads ended");

    /// <summary>Nothing else is the handle's to read: a note about it sent now is the next it reads.</summary>
    static async Task Nothing(Handle tester, Handle handle)
    {
        var marker = (await tester.SendAsync(Note(handle.Consumer, "marker"))).Seq;
        Assert.Equal(marker, (await Next(handle)).Message.Seq);
    }

    static Task Fired(CancellationToken ended)
    {
        var fired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ended.Register(() => fired.TrySetResult());
        return fired.Task.WaitAsync(Patience.Token);
    }

    [Fact]
    public async Task An_undone_key_is_free_until_a_unit_commits_it_once_across_handles_and_runs()
    {
        using var store = new SqliteStore(":memory:");
        var note = Broadcast("done@1") with { Key = "step" };
        Sent kept;
        await using (var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease))
        {
            var (tester, caller, _) = await Callers(kernel);
            using var undone = caller.BeginUnit();
            undone.Send(note);
            undone.Acknowledge(0);
            Assert.Equal(Verdict.Undone, (await undone.CommitAsync().WaitAsync(Patience.Token))[0].Verdict);
            using var unit = tester.BeginUnit();
            var first = unit.Send(note with { Body = "kept" });
            var again = unit.Send(note, caller);
            var sent = await unit.CommitAsync().WaitAsync(Patience.Token);
            kept = sent[first];
            Assert.Equal("kept", store.Get(kept.Seq)!.Message.Body);
            Assert.Equal(kept, sent[again]);
            Assert.Equal(kept.Seq, store.Load().LastSeq);
        }
        await using var next = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var before = store.Load().LastSeq;
        Assert.Equal(kept, await next.Attach(next.Members[0]).SendAsync(note).WaitAsync(Patience.Token));
        Assert.Equal(before, store.Load().LastSeq);
    }

    [Fact]
    public async Task A_keyed_call_after_an_open_returns_the_linked_answer_among_messages_with_the_same_about_and_re()
    {
        using var store = new SqliteStore(":memory:");
        Message request;
        Answer first;
        await using (var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease))
        {
            var (_, maker, reader) = await Callers(kernel);
            request = Act(reader.Consumer) with { Key = "question" };
            var call = maker.CallAsync(request);
            var take = await Next(reader);
            var other = Answered("ordinary") with { About = maker.Consumer, Re = take.Message.Seq };
            await reader.SendAdmittedAsync(other).WaitAsync(Patience.Token);
            var reply = await reader.Acknowledge(take.Receipt, Answered("answer")).WaitAsync(Patience.Token);
            await reader.SendAdmittedAsync(other).WaitAsync(Patience.Token);
            first = await call.WaitAsync(Patience.Token);
            Assert.Equal(reply.Seq, first.Reply!.Seq);
        }
        await using var next = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var before = store.Load().LastSeq;
        var answer = await next.Attach(next.Members[0]).CallAsync(request).WaitAsync(Patience.Token);
        Assert.Equal((first.Seq, first.Reply.Seq, "answer"), (answer.Seq, answer.Reply?.Seq, answer.Reply?.Message.Body));
        Assert.Equal(before, store.Load().LastSeq);
    }

    [Theory]
    [InlineData(Kinds.Ended)]
    [InlineData(Kinds.TimedOut)]
    [InlineData(Kinds.Interrupted)]
    [InlineData(Kinds.Refused)]
    public async Task A_keyed_request_after_an_open_returns_the_recorded_word_even_without_an_original_call(string word)
    {
        using var store = new SqliteStore(":memory:");
        Message request;
        Sent sent;
        await using (var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease))
        {
            var (tester, maker, reader) = await Callers(kernel);
            request = Act(reader.Consumer) with { Key = "question", Deadline = clock.Now.AddSeconds(10) };
            if (word == Kinds.Refused) request = request with { Kind = "held@1" };
            sent = await maker.SendAsync(request).WaitAsync(Patience.Token);
            if (word == Kinds.Interrupted)
            {
                await Next(reader);
                await reader.DisposeAsync();
                Assert.Equal(word, (await Next(maker)).Message.Message.Kind);
            }
            if (word == Kinds.Refused)
                await tester.Acknowledge((await Next(tester)).Receipt, Said("refuse") with { Text = "declined" }).WaitAsync(Patience.Token);
            if (word == Kinds.TimedOut)
            {
                clock.Now = request.Deadline!.Value;
                Assert.Equal(word, (await Next(maker)).Message.Message.Kind);
            }
        }
        await using var next = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var before = store.Load().LastSeq;
        var answer = await next.Attach(next.Members[0]).CallAsync(request).WaitAsync(Patience.Token);
        Assert.Equal(new Answer(sent.Seq, null, word, word == Kinds.Refused ? "declined" : null, null), answer);
        Assert.Equal(before, store.Load().LastSeq);
    }

    [Fact]
    public async Task Another_callers_unit_cannot_commit_a_withdrawal_while_the_makers_request_still_waits()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (_, maker, other) = await Callers(kernel);
        var request = Act(other.Consumer) with { Key = "question" };
        var sent = await maker.SendAdmittedAsync(request);
        using var unit = other.BeginUnit();
        var fact = unit.Send(Done());
        var withdraw = unit.Withdraw(request.Key);
        var results = await unit.CommitAsync().WaitAsync(Patience.Token);
        Assert.Equal((Verdict.Undone, Verdict.Denied), (results[fact].Verdict, results[withdraw].Verdict));
        Assert.Equal(sent.Seq, Assert.Single(store.Load().Requests).Seq);
    }

    [Fact]
    public async Task Rejoining_a_direct_request_changes_the_maker_only_at_commit_and_the_reply_and_attachment_follow_it()
    {
        using var store = new SqliteStore(":memory:");
        Message request;
        Read take;
        await using (var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease))
        {
            var (_, maker, reader) = await Callers(kernel);
            request = Act(reader.Consumer) with { Key = "q" };
            await maker.SendAdmittedAsync(request);
            take = await Next(reader);
        }
        await using var next = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, successor, worker) = await Callers(next);
        await Allow(tester, "kernel.request.rehome");
        await Allow(tester, "kernel.take.resume");
        using var undone = successor.BeginUnit();
        undone.Send(request);
        undone.Acknowledge(0);
        await undone.CommitAsync().WaitAsync(Patience.Token);
        Assert.Equal(take.Message.From, Assert.Single(store.Load().Requests).Maker);
        using var join = successor.BeginUnit();
        var (_, waiting) = join.Call(request);
        await join.CommitAsync().WaitAsync(Patience.Token);
        Assert.Equal(successor.Consumer, Assert.Single(store.Load().Requests).Maker);
        var resumed = await worker.SendAdmittedAsync(Verb("kernel.take.resume", new { seq = take.Message.Seq }));
        using var item = new Probe();
        await worker.Acknowledge(resumed.Made!.Value, Done(), item);
        var answer = await waiting.WaitAsync(Patience.Token);
        Assert.Equal((take.Message.Seq, successor.Consumer), (answer.Reply!.Message.Re, answer.Reply.Message.About));
        Assert.Same(item, answer.Attachment);
        Assert.Empty(store.Load().Takes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_resume_released_by_the_gate_reads_the_take_and_binds_its_token_only_for_the_calling_handle(bool replace)
    {
        using var record = new SqliteStore(":memory:");
        using var store = new Refusing(record);
        Message request;
        Read original;
        await using (var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease))
        {
            var (_, maker, reader) = await Callers(kernel);
            request = Act(reader.Consumer) with { Key = "q" };
            await maker.SendAdmittedAsync(request);
            original = await Next(reader);
        }
        await using var next = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var tester = await Tester(next);
        var worker = next.Attach(await Start(tester));
        await tester.SendAdmittedAsync(request);
        var seq = original.Message.Seq;
        var resuming = worker.CallAsync(Verb(Kinds.TakeResume, new { seq }));
        var approval = await Next(tester);
        if (replace)
        {
            await worker.DisposeAsync();
            await using var replacement = next.Attach(worker.Consumer);
            Assert.Equal(Kinds.Interrupted, (await resuming.WaitAsync(Patience.Token)).Word);
            store.RefuseGet = true;
            Assert.Equal(Verdict.Admitted, (await tester.Acknowledge(approval.Receipt, Said("once"))).Verdict);
            store.RefuseGet = false;
            Assert.Equal(Kinds.Released, (await Next(replacement)).Message.Message.Kind);
            return;
        }
        await tester.Acknowledge(approval.Receipt, Said("once"));
        var resumed = (await resuming.WaitAsync(Patience.Token)).Resumed!;
        Assert.Equal((original.Message, original.Pos, original.Attempt), (resumed.Message, resumed.Pos, resumed.Attempt));
        Assert.NotEqual(original.Receipt, resumed.Receipt);
        Assert.False(resumed.Ended.IsCancellationRequested);
        await tester.SendAdmittedAsync(Verb(Kinds.Withdraw, new { seq }));
        await Fired(resumed.Ended);
    }

    [Fact]
    public async Task Every_caller_on_an_open_key_waits_for_one_answer_and_only_the_first_gets_the_attachment()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, maker, reader) = await Callers(kernel);
        var request = Act(reader.Consumer) with { Key = "question" };
        var first = maker.CallAsync(request);
        var take = await Next(reader);
        using var unit = maker.BeginUnit();
        var again = unit.Call(request);
        var other = unit.Call(request, tester);
        var results = await unit.CommitAsync().WaitAsync(Patience.Token);
        Assert.All(results, sent => Assert.Equal(take.Message.Seq, sent.Seq));
        Assert.False(again.Answer.IsCompleted);
        using var item = new Probe();
        var reply = await reader.Acknowledge(take.Receipt, Answered(), item).WaitAsync(Patience.Token);
        var answers = await Task.WhenAll(first, again.Answer, other.Answer).WaitAsync(Patience.Token);
        Assert.All(answers, answer => Assert.Equal(reply.Seq, answer.Reply?.Seq));
        Assert.Same(item, answers[0].Attachment);
        Assert.Single(answers, a => a.Attachment is not null);
        await Nothing(tester, reader);
        await Nothing(tester, maker);
    }

    [Theory]
    [InlineData(Kinds.Refused)]
    [InlineData(Kinds.TimedOut)]
    [InlineData(Kinds.Released)]
    public async Task A_held_keyed_non_request_returns_its_word_and_what_it_made_on_resend(string word)
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var tester = await Tester(kernel);
        var sender = kernel.Attach(await Start(tester));
        var message = (word == Kinds.Released ? Verb(Kinds.ConsumerOpen, new { }) : Note(tester.Consumer)) with { Key = "held" };
        if (word == Kinds.TimedOut) await Register(tester, Rule(Effect.Ask, message.Kind) with { AskFor = FakeClock.Retry });
        var call = sender.CallAsync(message);
        if (word == Kinds.TimedOut)
        {
            var deadline = clock.Now + FakeClock.Retry;
            await clock.UntilWaiting(deadline, Patience.Token);
            clock.Now = deadline;
        }
        else
        {
            var ask = await Next(tester);
            store.Refuse = true;
            await Assert.ThrowsAsync<IOException>(() => tester.Acknowledge(ask.Receipt, Said("once")).WaitAsync(Patience.Token));
            store.Refuse = false;
            var answer = word == Kinds.Released ? Said("once") : Said("refuse") with { Text = "no" };
            await tester.Acknowledge(ask.Receipt, answer).WaitAsync(Patience.Token);
        }
        var first = await call.WaitAsync(Patience.Token);
        Assert.Equal(word, first.Word);
        if (word == Kinds.Released) Assert.NotNull(first.Made);
        var last = store.Load().LastSeq;
        Assert.Equal(first, await sender.CallAsync(message).WaitAsync(Patience.Token));
        Assert.Equal(first, await tester.CallAsync(message).WaitAsync(Patience.Token));
        Assert.Equal(last, store.Load().LastSeq);
    }

    [Fact]
    public async Task When_the_gate_would_ask_only_the_maker_can_rejoin_its_call_and_recover_its_answer()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, maker, reader) = await Callers(kernel);
        var request = Act(reader.Consumer) with { Kind = "held@1", Key = "question" };
        var first = maker.CallAsync(request);
        var ask = await Next(tester);
        var held = maker.CallAsync(request);
        await tester.Acknowledge(ask.Receipt, Said("once")).WaitAsync(Patience.Token);
        var take = await Next(reader);
        var open = maker.CallAsync(request);
        var reply = await reader.Acknowledge(take.Receipt, Answered()).WaitAsync(Patience.Token);
        var ended = maker.CallAsync(request);
        var answers = await Task.WhenAll(first, held, open, ended).WaitAsync(Patience.Token);
        Assert.All(answers, answer => Assert.Equal((take.Message.Seq, reply.Seq), (answer.Seq, answer.Reply?.Seq)));
        var other = await reader.CallAsync(request).WaitAsync(Patience.Token);
        Assert.Equal((0L, Kinds.Refused), (other.Seq, other.Word));
        Assert.Contains("new key", other.Reason);
        Assert.Equal(reply.Seq, store.Load().LastSeq);
    }

    [Fact]
    public async Task Another_consumer_waiting_by_key_leaves_a_plain_senders_answer_and_attachment_for_its_read()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, maker, reader) = await Callers(kernel);
        var request = Act(reader.Consumer) with { Key = "question" };
        await maker.SendAdmittedAsync(request).WaitAsync(Patience.Token);
        var take = await Next(reader);
        var other = tester.CallAsync(request);
        using var item = new Probe();
        var reply = await reader.Acknowledge(take.Receipt, Answered(), item).WaitAsync(Patience.Token);
        var answer = await other.WaitAsync(Patience.Token);
        Assert.Equal(reply.Seq, answer.Reply?.Seq);
        Assert.Null(answer.Attachment);
        await tester.SendAdmittedAsync(Note(maker.Consumer)).WaitAsync(Patience.Token);
        var read = await Next(maker);
        Assert.Equal(reply.Seq, read.Message.Seq);
        Assert.Same(item, read.Attachment);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancelling_one_wait_leaves_the_shared_request_and_its_answer_intact(bool sameMaker)
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, maker, reader) = await Callers(kernel);
        var request = Act(reader.Consumer) with { Key = "question" };
        var first = maker.CallAsync(request);
        var take = await Next(reader);
        using var stop = new CancellationTokenSource();
        using var unit = (sameMaker ? maker : tester).BeginUnit();
        var join = unit.Call(request, cancel: stop.Token);
        await unit.CommitAsync().WaitAsync(Patience.Token);
        stop.Cancel();
        await reader.Acknowledge(0).WaitAsync(Patience.Token);
        Assert.True(join.Answer.IsCompletedSuccessfully);
        Assert.Equal(new Answer(take.Message.Seq, null, Kinds.Ended, null, null), await join.Answer.WaitAsync(Patience.Token));
        Assert.False(take.Ended.IsCancellationRequested);
        var reply = await reader.Acknowledge(take.Receipt, Answered()).WaitAsync(Patience.Token);
        Assert.Equal(reply.Seq, (await first.WaitAsync(Patience.Token)).Reply?.Seq);
        Assert.Equal(reply.Seq, (await maker.CallAsync(request).WaitAsync(Patience.Token)).Reply?.Seq);
    }

    [Fact]
    public async Task A_resend_under_an_allowed_kind_is_judged_on_the_recorded_message_for_this_sender()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, maker, other) = await Callers(kernel);
        var request = Act(other.Consumer) with { Key = "question", Attrs = Attrs.None.With("target", "live") };
        var call = maker.CallAsync(request);
        await other.Acknowledge((await Next(other)).Receipt, Answered()).WaitAsync(Patience.Token);
        var first = await call.WaitAsync(Patience.Token);
        await Register(tester, Rule(Effect.Deny, request.Kind, new Test("msg.sender", Op.Eq, Value.Of(other.Consumer)),
            new Test("msg.subject", Op.Eq, Value.Of(request.Subject)), new Test("msg.about", Op.Eq, Value.Of(other.Consumer)),
            new Test("msg.target", Op.Eq, Value.Of("live"))));
        var denied = await other.SendAsync(request with { Key = null }).WaitAsync(Patience.Token);
        var disguise = Broadcast("done@1", "other") with { Key = request.Key };
        var answer = await other.CallAsync(disguise).WaitAsync(Patience.Token);
        Assert.Equal(new Answer(0, null, Kinds.Refused, denied.Reason, null), answer);
        Assert.Equal(first.Reply!.Seq, (await maker.CallAsync(request).WaitAsync(Patience.Token)).Reply?.Seq);
        Assert.Equal(denied.Seq, store.Load().LastSeq);
    }

    [Fact]
    public async Task A_denied_resend_in_the_same_unit_undoes_the_original_send_and_frees_its_key()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, other, _) = await Callers(kernel);
        await Register(tester, Rule(Effect.Deny, "fact@1"));
        var fact = Broadcast("fact@1") with { Key = "fact" };
        using var unit = tester.BeginUnit();
        unit.Send(fact);
        unit.Send(Broadcast("done@1") with { Key = fact.Key }, other);
        var results = await unit.CommitAsync().WaitAsync(Patience.Token);
        Assert.Equal([Verdict.Undone, Verdict.Denied], results.Select(r => r.Verdict));
        Assert.Null(store.Find(fact.Key!));
    }

    [Fact]
    public async Task A_key_ends_inside_the_answering_unit_and_reopens_on_undo()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (_, maker, reader) = await Callers(kernel);
        var request = Act(reader.Consumer) with { Key = "question" };
        var sent = await maker.SendAdmittedAsync(request).WaitAsync(Patience.Token);
        var take = await Next(reader);
        foreach (var refuse in new[] { true, false })
        {
            using var unit = reader.BeginUnit();
            var reply = unit.Acknowledge(take.Receipt, Answered());
            var again = unit.Call(request, maker);
            if (refuse) unit.Acknowledge(0);
            var results = await unit.CommitAsync().WaitAsync(Patience.Token);
            var answer = await again.Answer.WaitAsync(Patience.Token);
            if (refuse) Assert.Equal(Kinds.Refused, answer.Word);
            else Assert.Equal((sent.Seq, results[reply].Seq), (answer.Seq, answer.Reply?.Seq));
        }
    }

    [Fact]
    public async Task A_refused_unit_needs_no_reload_and_keeps_the_earlier_approval_of_a_message_held_again()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var tester = await Tester(kernel);
        var sender = kernel.Attach(await Start(tester));
        var held = await sender.SendAsync(Note(tester.Consumer));
        await Register(tester, Rule(Effect.Ask, "note@1"));
        await tester.Acknowledge((await Next(tester)).Receipt, Said("once"));
        var pending = await Next(tester);
        Assert.Equal(Kinds.Ask, pending.Message.Message.Kind);
        store.RefuseLoad = true;
        var unit = tester.BeginUnit();
        unit.Send(Verb(Kinds.ConsumerEnd, new { consumer = sender.Consumer }));
        unit.Acknowledge(0);
        await unit.CommitAsync().WaitAsync(Patience.Token);
        await tester.Acknowledge(pending.Receipt, Said("once")).WaitAsync(Patience.Token);
        Assert.Equal(held.Seq, (await Next(tester)).Message.Seq);
    }

    [Fact]
    public async Task A_unit_keeps_each_senders_judgement_and_sequence_including_a_held_request_and_a_timer()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var tester = await Tester(kernel);
        var other = kernel.Attach(await Start(tester));
        await tester.SendAsync(Note(other.Consumer));
        var note = await Next(other);
        var before = store.Written;
        var unit = tester.BeginUnit();
        var fact = unit.Send(Broadcast("fact@1"));
        var held = unit.Send(Act(tester.Consumer), by: other, re: fact);
        var timer = unit.Send(Note(other.Consumer) with { Due = clock.Now.AddMinutes(1) });
        var ack = unit.Acknowledge(note.Receipt, by: other);
        var sent = await unit.CommitAsync().WaitAsync(Patience.Token);
        Assert.Equal(before + 1, store.Written);
        Assert.Equal([Verdict.Admitted, Verdict.Held, Verdict.Scheduled, Verdict.Admitted], sent.Select(s => s.Verdict));
        Assert.Equal(tester.Consumer, store.Get(sent[fact].Seq)!.From);
        Assert.Equal(note.Message.Seq, sent[ack].Seq);
        var waiting = State.From(store.Load());
        var request = waiting.Held[sent[held].Seq];
        Assert.Equal((other.Consumer, sent[fact].Seq), (request.From, request.Message.Re));
        Assert.Contains(sent[timer].Seq, waiting.Timers.Keys);
        var ask = await Next(tester);
        Assert.Equal(request.Seq, ask.Message.Message.Re);
        await tester.Acknowledge(ask.Receipt, Said("once"));
        Assert.Equal(request.Seq, (await Next(tester)).Message.Seq);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task A_refusal_anywhere_in_a_unit_undoes_the_fact_answer_give_back_and_start_and_only_current_takes_can_commit(int at)
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, caller, reader) = await Callers(kernel);
        await Register(tester, Rule(Effect.Deny, "fact@1"));
        await tester.DeclareAndJoinAsync("team", ["act@1"], 1, FakeClock.Lease, startAtCommit: true).WaitAsync(Patience.Token);
        var item = new Probe();
        var work = caller.CallAsync(Broadcast("act@1") with { Request = true, Deadline = clock.Now.AddDays(1) }, item);
        var lost = await Next(tester);
        clock.Now += FakeClock.Lease;
        await tester.SendAdmittedAsync(Note(tester.Consumer)).WaitAsync(Patience.Token);
        var again = await Next(tester);
        Assert.Equal(lost.Message.Seq, again.Message.Seq);
        Assert.True(lost.Ended.IsCancellationRequested);
        Assert.Same(item, again.Attachment);
        var call = caller.CallAsync(Act(reader.Consumer));
        var act = await Next(reader);
        Assert.True(act.Started);
        await tester.SendAsync(Note(reader.Consumer));
        var note = await Next(reader);
        var last = store.Load().LastSeq;
        var fact = Broadcast("fact@1") with { Key = "one" };
        Task<Sent[]> Step(Action<Unit>? refuse = null)
        {
            var unit = tester.BeginUnit();
            List<Action> writes = [() => unit.Send(fact), () => unit.Acknowledge(act.Receipt, Answered(), reader),
                () => unit.GiveBack(note.Receipt, clock.Now, reader), () => unit.Start(again.Receipt)];
            if (refuse is not null) writes.Insert(at, () => refuse(unit));
            foreach (var write in writes) write();
            return unit.CommitAsync().WaitAsync(Patience.Token);
        }
        async Task<Sent> Refused(Action<Unit> refuse, Verdict expected, long seq = 0)
        {
            var results = await Step(refuse);
            var kept = store.Load();
            Assert.Equal(last, kept.LastSeq);
            Assert.Equal([again.Receipt, act.Receipt], kept.Takes.Select(t => t.Receipt).Order());
            Assert.False(kept.Takes.Single(t => t.Receipt == again.Receipt).Started);
            Assert.False(call.IsCompleted || work.IsCompleted);
            Assert.Equal(5, results.Length);
            var why = results[at];
            Assert.All(results.Where((_, i) => i != at), s => Assert.Equal(new Sent(0, Verdict.Undone), s));
            Assert.Equal((seq, expected), (why.Seq, why.Verdict));
            Assert.NotNull(why.Reason);
            return why;
        }
        var blocked = fact with { Key = "denied" };
        var denied = await Refused(u => u.Send(blocked, reader, re: at > 0 ? 0 : null), Verdict.Denied, ++last);
        Assert.Equal(blocked, store.Get(denied.Seq)!.Message);
        Assert.Equal(denied, await Refused(u => u.Send(blocked), Verdict.Denied, denied.Seq));
        var request = Broadcast("unread@1") with { Request = true, Deadline = clock.Now.AddHours(1), Key = "unread" };
        var unread = await Refused(u => u.Send(request), Verdict.Unread, ++last);
        Assert.Equal(request, store.Get(unread.Seq)!.Message);
        Assert.Equal(unread, store.Find(request.Key!));
        await Refused(u => u.Acknowledge(note.Receipt), Verdict.Denied);
        await Refused(u => u.Acknowledge(lost.Receipt, Answered()), Verdict.Denied);
        await Refused(u => u.Start(lost.Receipt), Verdict.Denied);
        await Refused(u => u.Start(again.Receipt, reader), Verdict.Denied);
        var sent = await Step();
        Assert.Equal(fact, store.Get(sent[0].Seq)!.Message);
        Assert.Equal(sent[1].Seq, (await call.WaitAsync(Patience.Token)).Reply!.Seq);
        Assert.Equal(note.Message.Seq, sent[2].Seq);
        Assert.Equal(2, (await Next(reader)).Attempt);
        Assert.Equal(new Sent(lost.Message.Seq, Verdict.Admitted), sent[3]);
        await tester.DisposeAsync();
        Assert.Equal(Kinds.Interrupted, (await work.WaitAsync(Patience.Token)).Word);
    }

    [Fact]
    public async Task A_rule_named_by_a_refusal_keeps_its_id_even_when_its_registration_is_undone()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var tester = await Tester(kernel);
        var sender = kernel.Attach(await Start(tester));
        var unit = tester.BeginUnit();
        unit.Send(Registration(Rule(Effect.Deny, "fact@1")));
        var index = unit.Send(Broadcast("fact@1") with { Key = "fact" }, sender);
        var denied = (await unit.CommitAsync().WaitAsync(Patience.Token))[index];
        var decision = Assert.Single(store.Last!.Decisions);
        var id = Assert.Single(decision.By);
        var loaded = store.Load();
        Assert.Empty(loaded.Conditions);
        Assert.True((await Allow(tester, "other@1").WaitAsync(Patience.Token)).Made > id);
        Assert.Equal(id, loaded.LastCondition);
        Assert.Contains("undone", decision.Error);
        Assert.Equal(decision.Error, denied.Reason);
        Assert.Equal(denied, store.Find("fact"));
    }

    [Fact]
    public async Task A_stale_receipt_undoes_the_rule_but_its_id_stays_reserved_across_an_open()
    {
        using var store = new SqliteStore(":memory:");
        long reserved;
        await using (var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease))
        {
            var tester = kernel.Attach(kernel.Members[0]);
            reserved = store.Load().LastCondition + 1;
            using var unit = tester.BeginUnit();
            unit.Send(Registration(Rule(Effect.Deny, "fact@1")));
            unit.Acknowledge(0);
            Assert.Equal(Verdict.Undone, (await unit.CommitAsync().WaitAsync(Patience.Token))[0].Verdict);
        }
        Assert.Empty(store.Load().Conditions);
        await using var next = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var rule = await Allow(next.Attach(next.Members[0]), "other@1").WaitAsync(Patience.Token);
        Assert.True(rule.Made > reserved);
    }

    [Fact]
    public async Task A_late_answer_in_a_refused_unit_ends_its_take_when_the_decision_is_written()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, caller, reader) = await Callers(kernel);
        var act = await caller.SendAsync(Act(reader.Consumer));
        var take = await Next(reader);
        var withdraw = Verb(Kinds.Withdraw, new { seq = act.Seq });
        var undone = caller.BeginUnit();
        undone.Send(withdraw);
        undone.Acknowledge(take.Receipt, Answered(), reader);
        await undone.CommitAsync().WaitAsync(Patience.Token);
        Assert.Equal(Verdict.Admitted, (await reader.Renew(take.Receipt).WaitAsync(Patience.Token)).Verdict);
        await caller.SendAdmittedAsync(withdraw);
        Task<Sent[]> Reply()
        {
            var unit = tester.BeginUnit();
            unit.Send(Broadcast("fact@1"));
            unit.Acknowledge(take.Receipt, Answered(), reader);
            return unit.CommitAsync().WaitAsync(Patience.Token);
        }
        store.Refuse = true;
        await Assert.ThrowsAsync<IOException>(Reply);
        store.Refuse = false;
        var late = (await Reply())[1];
        var decision = Assert.Single(store.Last!.Decisions);
        Assert.Equal(("late", late.Seq, late.Reason), (decision.Outcome, decision.Seq, decision.Error));
        Assert.Equal(Answered() with { Re = act.Seq }, Assert.Single(store.Last.Messages).Message);
        Assert.Equal(Verdict.Denied, (await reader.Acknowledge(take.Receipt).WaitAsync(Patience.Token)).Verdict);
    }

    [Theory]
    [InlineData("first@1")]
    [InlineData("answer@1")]
    [InlineData("last@1")]
    public async Task A_record_cut_during_a_unit_reopens_with_the_original_take_and_no_part_of_the_unit(string cut)
    {
        var path = Path.Combine(Path.GetTempPath(), $"daoris-kernel-{Guid.NewGuid():N}.db");
        try
        {
            using (new SqliteStore(path)) { }
            using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                db.Open();
                using var stop = db.CreateCommand();
                stop.CommandText = $"CREATE TRIGGER cut AFTER INSERT ON messages WHEN NEW.kind = '{cut}' BEGIN SELECT RAISE(ROLLBACK, 'cut'); END";
                stop.ExecuteNonQuery();
            }
            Loaded before;
            using (var store = new SqliteStore(path))
            {
                var closing = new Refusing(store) { CloseOnFailure = true };
                await using var kernel = Microkernel.Open(closing, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
                var tester = kernel.Attach(kernel.Members[0]);
                await tester.DeclareAndJoinAsync("work", ["work@1"], 1, FakeClock.Lease);
                await tester.SendAsync(Broadcast("work@1") with { Request = true, Deadline = clock.Now.AddHours(1) });
                var take = await Next(tester);
                before = store.Load();
                var unit = tester.BeginUnit();
                unit.Send(Broadcast("first@1"));
                unit.Acknowledge(take.Receipt, Done("answer@1"));
                unit.Send(Broadcast("last@1"));
                await Assert.ThrowsAsync<SqliteException>(() => unit.CommitAsync().WaitAsync(Patience.Token));
                await Assert.ThrowsAsync<InvalidOperationException>(() => tester.SendAsync(Broadcast("later@1")).WaitAsync(Patience.Token));
            }
            using var reopened = new SqliteStore(path);
            var after = reopened.Load();
            Assert.Equal((before.LastSeq, before.LastPos), (after.LastSeq, after.LastPos));
            Assert.Equal(Assert.Single(before.Takes), Assert.Single(after.Takes));
            Assert.True(Assert.Single(after.Requests).Taken);
        }
        finally
        {
            foreach (var f in new[] { path, path + "-wal", path + "-shm" }) File.Delete(f);
        }
    }

    [Fact]
    public async Task A_failed_watch_replay_stops_reads_but_the_committed_unit_and_its_caller_already_have_their_results()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, caller, reader) = await Callers(kernel);
        var call = caller.CallAsync(Act(reader.Consumer));
        var act = await Next(reader);
        var kinds = new[] { "fact@1" };
        await tester.DeclareAndJoinAsync("history", kinds, fromStart: true);
        var waiting = tester.ReadAsync();
        store.RefuseReplay = true;
        var unit = tester.BeginUnit();
        var fact = unit.Send(Broadcast(kinds[0]));
        var reply = unit.Acknowledge(act.Receipt, Answered(), reader);
        unit.Send(Verb(Kinds.GroupCreate, new { name = "history", kinds, watches = true, fromStart = true }));
        var commit = unit.CommitAsync();
        Assert.Null(await waiting.WaitAsync(Patience.Token));
        var answer = await call.WaitAsync(Patience.Token);
        Assert.Equal((true, null), (commit.IsCompletedSuccessfully, answer.Word));
        var results = await commit.WaitAsync(Patience.Token);
        Assert.Equal(results[reply].Seq, answer.Reply!.Seq);
        Assert.Equal(kinds[0], inner.Get(results[fact].Seq)!.Message.Kind);
    }

    [Fact]
    public async Task A_unit_routes_a_fast_answer_to_the_session_call_even_before_the_runtime_awaits_commit()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (runtime, session, reader) = await Callers(kernel);
        var unit = runtime.BeginUnit();
        var fact = unit.Send(Broadcast("fact@1"));
        var (index, answer) = unit.Call(Act(reader.Consumer), by: session, re: fact);
        var commit = unit.CommitAsync();
        unit.Dispose();
        var act = await Next(reader);
        var reply = await reader.Acknowledge(act.Receipt, Answered());
        await Nothing(runtime, session);
        var results = await commit.WaitAsync(Patience.Token);
        Assert.Equal((session.Consumer, results[fact].Seq), (act.Message.From, act.Message.Message.Re));
        Assert.Equal(results[index].Seq, act.Message.Seq);
        Assert.Equal(reply.Seq, (await answer.WaitAsync(Patience.Token)).Reply!.Seq);
    }

    [Fact]
    public async Task A_unit_arms_withdrawal_at_commit_and_can_end_a_call_in_that_same_commit()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, caller, reader) = await Callers(kernel);
        using var stop = new CancellationTokenSource();
        var unit = tester.BeginUnit();
        var (index, answer) = unit.Call(Act(reader.Consumer), caller, cancel: stop.Token);
        var before = store.Load().LastSeq;
        stop.Cancel();
        Assert.False(answer.IsCompleted);
        var sent = await unit.CommitAsync().WaitAsync(Patience.Token);
        Assert.Equal(before + 1, sent[index].Seq);
        Assert.Equal(Kinds.Ended, (await answer.WaitAsync(Patience.Token)).Word);
        await Nothing(tester, reader);

        var ending = tester.BeginUnit();
        var act = ending.Call(Act(reader.Consumer), caller);
        var verb = ending.Call(Verb(Kinds.ConsumerEnd, new { consumer = reader.Consumer }));
        var results = await ending.CommitAsync().WaitAsync(Patience.Token);
        var ended = await act.Answer.WaitAsync(Patience.Token);
        Assert.Equal((results[act.Index].Seq, Kinds.Ended), (ended.Seq, ended.Word));
        Assert.Equal(reader.Consumer, (await verb.Answer.WaitAsync(Patience.Token)).Made);
        await Nothing(tester, caller);
    }

    [Fact]
    public async Task An_uncommitted_call_ends_on_disposal_refusal_or_write_failure_and_never_withdraws()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, caller, reader) = await Callers(kernel);
        using var stop = new CancellationTokenSource();
        var abandoned = tester.BeginUnit();
        var unsent = abandoned.Call(Act(reader.Consumer), caller, cancel: stop.Token);
        abandoned.Dispose();
        Assert.True(unsent.Answer.IsCompletedSuccessfully);
        var refused = await unsent.Answer.WaitAsync(Patience.Token);
        Assert.Equal((0L, Kinds.Refused), (refused.Seq, refused.Word));
        await Assert.ThrowsAsync<InvalidOperationException>(() => abandoned.CommitAsync().WaitAsync(Patience.Token));

        var unit = tester.BeginUnit();
        var first = unit.Call(Act(reader.Consumer), caller, cancel: stop.Token);
        var denied = unit.Call(Act(reader.Consumer) with { Deadline = clock.Now }, caller);
        var last = unit.Call(Act(reader.Consumer), caller);
        var sent = await unit.CommitAsync().WaitAsync(Patience.Token);
        var answers = await Task.WhenAll(first.Answer, denied.Answer, last.Answer).WaitAsync(Patience.Token);
        Assert.All(answers, a => Assert.Equal(Kinds.Refused, a.Word));
        Assert.Equal([0L, sent[denied.Index].Seq, 0L], answers.Select(a => a.Seq));

        var failed = tester.BeginUnit();
        var pending = failed.Call(Act(reader.Consumer), caller, cancel: stop.Token);
        store.Refuse = true;
        await Assert.ThrowsAsync<IOException>(() => failed.CommitAsync().WaitAsync(Patience.Token));
        await Assert.ThrowsAsync<IOException>(() => pending.Answer.WaitAsync(Patience.Token));
        store.Refuse = false;
        stop.Cancel();
        Assert.Equal(sent[denied.Index].Seq + 1, (await tester.SendAsync(Note(reader.Consumer))).Seq);
        Assert.Equal("note@1", (await Next(reader)).Message.Message.Kind);
    }

    [Fact]
    public async Task A_unit_cannot_use_a_handle_from_another_kernel_or_a_replacement_for_a_detached_handle()
    {
        using var one = new SqliteStore(":memory:");
        using var two = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(one, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        await using var other = Microkernel.Open(two, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var tester = await Tester(kernel);
        var unit = tester.BeginUnit();
        Assert.Throws<ArgumentException>(() => unit.Send(Broadcast("note@1"), other.Attach(other.Members[0])));
        var member = kernel.Attach(await Start(tester));
        var before = one.Load().LastSeq;
        unit.Send(Broadcast("fact@1"));
        var call = unit.Call(Broadcast("note@1"), member);
        await member.DisposeAsync();
        kernel.Attach(member.Consumer);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => unit.CommitAsync().WaitAsync(Patience.Token));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => call.Answer.WaitAsync(Patience.Token));
        Assert.Equal(before, one.Load().LastSeq);
    }

    [Fact]
    public async Task A_reader_reads_in_read_position_order_across_its_groups_and_what_is_about_it_and_what_it_gives_back_is_read_again_when_it_said()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var tester = await Tester(kernel);
        var (a, c) = (await Start(tester), await Start(tester));
        await Allow(tester, "note@1");
        await Group(tester, "team", ["note@*"], members: [c]);
        var handleA = kernel.Attach(a);
        var handleC = kernel.Attach(c);

        await handleA.SendAsync(Broadcast("note@1", "t") with { Body = "first" });
        foreach (var body in new[] { "second", "third" }) await handleA.SendAsync(Note(c) with { Body = body });
        var first = await Next(handleC);
        Assert.Equal(("first", "second", "third"), (first.Message.Message.Body, (await Next(handleC)).Message.Message.Body,
            (await Next(handleC)).Message.Message.Body));   // its group's and its own, in order; how to work through them is the reader's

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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_give_back_cannot_follow_a_start_in_the_same_unit_or_later(bool together)
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var reader = kernel.Attach(kernel.Members[0]);
        await reader.DeclareAndJoinAsync("team", ["act@1"], 1, FakeClock.Lease, startAtCommit: true).WaitAsync(Patience.Token);
        await reader.SendAdmittedAsync(Broadcast("act@1") with { Request = true, Deadline = clock.Now.AddHours(1) }).WaitAsync(Patience.Token);
        var receipt = (await Next(reader)).Receipt;
        using var unit = reader.BeginUnit();
        unit.Start(receipt);
        if (together) unit.GiveBack(receipt, clock.Now);
        var results = await unit.CommitAsync().WaitAsync(Patience.Token);
        var back = together ? results[1] : await reader.GiveBack(receipt, clock.Now).WaitAsync(Patience.Token);
        Assert.Equal(Verdict.Denied, back.Verdict);
        Assert.Equal(together ? Verdict.Undone : Verdict.Admitted, results[0].Verdict);
        Assert.Equal(!together, Assert.Single(store.Load().Takes).Started);
        Assert.Equal(Verdict.Admitted, (await reader.Acknowledge(receipt, Done()).WaitAsync(Patience.Token)).Verdict);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task After_a_restart_on_disk_only_untaken_work_is_read_and_only_a_committed_start_holds_the_limit_for_one_lease(bool startAtCommit)
    {
        var path = Path.Combine(Path.GetTempPath(), $"daoris-kernel-{Guid.NewGuid():N}.db");
        try
        {
            long taken, left, first;
            async Task<Handle> Run(Microkernel kernel)
            {
                var member = await Tester(kernel);
                await member.DeclareAndJoinAsync("scheduler", ["work.*"], 1, FakeClock.Lease, startAtCommit).WaitAsync(Patience.Token);
                return member;
            }
            using (var store = new SqliteStore(path))
            {
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
                var member = await Run(kernel);
                (taken, left) = ((await member.SendAsync(Broadcast("work.run@1"))).Seq, (await member.SendAsync(Broadcast("work.run@1", "task-2"))).Seq);
                var take = await Next(member);
                Assert.Equal(!startAtCommit, take.Started);
                first = take.Receipt;   // taken, never acknowledged; the group's limit of one leaves the other untaken
                if (!take.Started)
                {
                    using var unit = member.BeginUnit();
                    unit.Start(first);
                    await unit.CommitAsync().WaitAsync(Patience.Token);
                }
            }
            using (var store = new SqliteStore(path))
            {
                await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
                var member = await Run(kernel);
                Assert.Equal(startAtCommit, store.Load().Takes.Any(t => t.Seq == taken));
                clock.Now += FakeClock.Lease;
                var next = await Next(member);
                Assert.Equal((left, 1), (next.Message.Seq, next.Attempt));   // the one taken is never read again
                Assert.True(next.Receipt > first, $"receipt {next.Receipt} after {first}");   // a take id is never one an earlier run issued
                var told = Enumerable.Range(1, (int)store.Load().LastSeq).Select(i => store.Get(i)!.Message).Single(m => m.Kind == Kinds.Interrupted);
                Assert.Equal(((long?)null, (long?)taken, "scheduler"), (told.About, told.Re, (told.Attrs["group"] as Value.Text)?.V));
            }
            using (var record = new SqliteConnection($"Data Source={path};Pooling=False"))   // the kernel's gone: the record is read as a service reads it
            {
                record.Open();
                using var last = new SqliteCommand($"SELECT outcome FROM decisions WHERE seq = {taken} ORDER BY id DESC LIMIT 1", record);
                Assert.Equal("interrupted", last.ExecuteScalar());   // the record keeps what became of the one taken
            }
        }
        finally
        {
            foreach (var f in new[] { path, path + "-wal", path + "-shm" }) File.Delete(f);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Shutdown_disposes_only_a_loan_still_waiting_for_a_committed_start(bool start)
    {
        using var store = new SqliteStore(":memory:");
        var item = new Probe();
        await using (var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease))
        {
            var reader = kernel.Attach(kernel.Members[0]);
            await reader.DeclareAndJoinAsync("files", ["write@1"], 1, FakeClock.Lease, startAtCommit: true).WaitAsync(Patience.Token);
            await reader.SendAsync(Broadcast("write@1"), item).WaitAsync(Patience.Token);
            var take = await Next(reader);
            Assert.Same(item, take.Attachment);
            if (start)
            {
                using var unit = reader.BeginUnit();
                unit.Start(take.Receipt);
                await unit.CommitAsync().WaitAsync(Patience.Token);
            }
        }
        Assert.Equal(start ? 0 : 1, item.Times);
    }

    [Fact]
    public async Task A_live_object_needs_exactly_one_possible_reader_and_a_watching_group_is_never_one()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var tester = await Tester(kernel);
        var (files, patroller) = (kernel.Attach(await Start(tester)), kernel.Attach(await Start(tester)));
        await tester.DeclareAndJoinAsync("files", ["write@*"], 1, FakeClock.Lease, startAtCommit: true).WaitAsync(Patience.Token);
        await tester.SendAdmittedAsync(Verb(Kinds.GroupJoin, new { group = "files", consumer = files.Consumer })).WaitAsync(Patience.Token);
        await Group(tester, "patrol", ["write@*"], watches: true, members: [patroller.Consumer]);
        var (one, two) = (new Probe(), new Probe());
        Assert.Equal(Verdict.Admitted, (await tester.SendAsync(Broadcast("write@1"), one)).Verdict);
        var watch = await Next(patroller);
        Assert.False(watch.Started);
        Assert.Null(watch.Attachment);
        Task<Read>? lost = null, next = null;
        await tester.SendAsync(new Message(null!, "shapeless"), new Probe(then: () =>
        {
            lost = Next(files);
            _ = tester.SendAsync(Verb(Kinds.ConsumerEnd, new { consumer = files.Consumer }));
            next = Next(tester);
        })).WaitAsync(Patience.Token);
        Assert.Null((await lost!).Attachment);
        Assert.Same(one, (await next!).Attachment);
        await Group(tester, "copies", ["write@*"]);
        Assert.Equal(Verdict.Denied, (await tester.SendAsync(Broadcast("write@1", "task-2"), two)).Verdict);   // two taking groups: refused
        Assert.Equal((0, 1), (one.Times, two.Times));
    }

    [Fact]
    public async Task An_attach_names_the_one_live_unattached_consumer()
    {
        using var store = new SqliteStore(":memory:");
        long last;
        await using (var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease))
        {
            var tester = await Tester(kernel);
            var (c, ended) = (await Start(tester), await Start(tester));
            await tester.SendAsync(Verb(Kinds.ConsumerEnd, new { consumer = ended }));
            kernel.Attach(c);
            foreach (var refused in new[] { c, ended, ended + 1 })   // attached already, ended, never issued
                Assert.Throws<InvalidOperationException>(() => kernel.Attach(refused));
            last = c;
        }
        await using var again = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        Assert.Throws<InvalidOperationException>(() => again.Attach(last));   // the last run's, ended by this open
    }

    [Fact]
    public async Task A_released_caller_can_attach_during_the_wake_and_an_immediate_answer_waits_until_after_it()
    {
        using var resume = new ManualResetEventSlim();
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var tester = await Tester(kernel);
        async Task<Handle> Open(Handle by)
        {
            var answer = await by.CallAsync(Verb(Kinds.ConsumerOpen, new { })).WaitAsync(Patience.Token);
            return kernel.Attach(answer.Made!.Value);
        }

        var caller = await Open(tester);
        var held = Open(caller);
        var ask = await Next(tester);
        Assert.Equal(Kinds.Ask, ask.Message.Message.Kind);
        Assert.False(held.IsCompleted);

        // A call without a waiter makes the loop drop its answer's attachment in Waits.Woke.
        await kernel.Run(tester, new Command.Send(tester.Consumer, Act(tester.Consumer), Call: true));
        var other = await Next(tester);
        var stall = new Probe(then: () => resume.Wait(Patience.Token));
        var immediate = new Waits.Caller(tester);
        try
        {
            // Queue on the loop so the same batch pauses inside Woke for the attach.
            await tester.SendAsync(new Message(null!, "shapeless"), new Probe(then: () =>
            {
                _ = tester.Acknowledge(ask.Receipt, Said("once"));
                _ = tester.Acknowledge(other.Receipt, Answered(), stall);
                _ = kernel.Run(tester, new Command.Send(tester.Consumer, Verb(Kinds.ConsumerOpen, new { }), Call: true), caller: immediate);
            }));
            await stall.Gone.WaitAsync(Patience.Token);
            await held.WaitAsync(Patience.Token);
            Assert.False(immediate.Done.Task.IsCompleted);
        }
        finally { resume.Set(); }
        kernel.Attach((await immediate.Done.Task.WaitAsync(Patience.Token)).Made!.Value);
    }

    [Fact]
    public async Task A_disposed_handle_does_nothing_its_reads_end_and_it_never_touches_its_successors_take()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (_, caller, reader) = await Callers(kernel);
        await caller.SendAsync(About(reader.Consumer, "done@1"));
        var d = await Next(reader);
        await reader.DisposeAsync();
        var next = kernel.Attach(reader.Consumer);
        var note = await caller.SendAsync(About(reader.Consumer, "done@1", "task-2"));
        var taken = await Next(next);
        Assert.Equal(note.Seq, taken.Message.Seq);   // what the last handle took went with it, interrupted
        var carried = new Probe();
        foreach (var late in new Func<Task>[] { () => reader.GiveBack(d.Receipt, clock.Now), () => reader.Acknowledge(d.Receipt), () => reader.Renew(d.Receipt),
            () => reader.SendAsync(About(caller.Consumer, "done@1"), carried), () => reader.CallAsync(Act(reader.Consumer, "task-2")) })
            await Assert.ThrowsAsync<ObjectDisposedException>(late);
        Assert.Null(await reader.ReadAsync());
        var last = store.Load().LastSeq;
        await Assert.ThrowsAsync<ObjectDisposedException>(() => kernel.Run(reader, new Command.Send(reader.Consumer, About(caller.Consumer, "done@1"))));   // past its check as it detached: the loop drops it
        Assert.Equal((1, last), (carried.Times, store.Load().LastSeq));
        Assert.Equal(Verdict.Admitted, (await next.Acknowledge(taken.Receipt)).Verdict);   // still the successor's take
    }

    [Fact]
    public async Task A_handle_that_attaches_while_the_last_one_leaves_keeps_its_own_takes_and_calls()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, caller, reader) = await Callers(kernel);
        await tester.SendAsync(Note(reader.Consumer));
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
        Assert.Equal(Verdict.Admitted, (await next.Acknowledge(taken.Receipt)).Verdict);   // its own take, not cut with the last handle's
        await caller.Acknowledge(act.Receipt, Answered("mine"));
        Assert.Equal("mine", (await call.WaitAsync(Patience.Token)).Reply?.Message.Body);   // and its own call
    }

    [Fact]
    public async Task An_answer_to_a_call_whose_handle_detached_is_its_consumers_next_handle_to_read()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, caller, reader) = await Callers(kernel);
        var call = caller.CallAsync(Act(reader.Consumer));
        var act = await Next(reader);
        await caller.DisposeAsync();
        Assert.Equal(Kinds.Interrupted, (await call.WaitAsync(Patience.Token)).Word);
        var answer = await reader.Acknowledge(act.Receipt, Answered("after"));
        await tester.SendAsync(Note(caller.Consumer, "marker"));
        Assert.Equal(answer.Seq, (await Next(kernel.Attach(caller.Consumer))).Message.Seq);   // no call takes it: read before what came after
    }

    [Fact]
    public async Task A_batch_the_record_refuses_is_undone_and_its_sender_told()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var tester = await Tester(kernel);
        store.Refuse = true;
        await Assert.ThrowsAsync<IOException>(() => Start(tester));
        store.Refuse = false;
        var id = await Start(tester);
        Assert.Equal(2, id);   // the tester is 1; the refused start minted nothing that stayed
    }

    [Fact]
    public async Task What_is_about_a_consumer_is_owed_as_it_was_after_a_batch_the_record_refuses()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, caller, reader) = await Callers(kernel);
        var call = caller.CallAsync(Act(reader.Consumer));
        var act = await Next(reader);
        store.Refuse = true;
        var (back, ghost) = (reader.GiveBack(act.Receipt, clock.Now), tester.SendAsync(Note(reader.Consumer, "task-2")));   // a message about the reader in a batch undone
        await Assert.ThrowsAsync<IOException>(() => back);
        await Assert.ThrowsAsync<IOException>(() => ghost);
        store.Refuse = false;
        await reader.Acknowledge(act.Receipt, Answered("done"));   // the take, in memory only, was not lost with the batch undone
        Assert.Equal("done", (await call.WaitAsync(Patience.Token)).Reply?.Message.Body);
        await Nothing(tester, reader);   // no row of the undone message stayed to be read
    }

    [Fact]
    public async Task A_take_cut_as_its_handle_detaches_is_cut_again_until_the_record_takes_a_batch()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, caller, _) = await Callers(kernel);
        var doer = kernel.Attach(await Start(tester));
        var cut = caller.CallAsync(Act(doer.Consumer));
        await Next(doer);
        store.Refuse = true;
        await doer.DisposeAsync();
        await clock.UntilWaiting(clock.Now + FakeClock.Retry, Patience.Token);   // the cut's batch refused: tried again a retry span on
        store.Refuse = false;
        clock.Now += FakeClock.Retry;
        Assert.Equal(Kinds.Interrupted, (await cut.WaitAsync(Patience.Token)).Word);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_failed_take_keeps_its_handles_reads_in_order_until_retry_without_blocking_other_handles(bool watching)
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner, () => clock.Now = clock.NextDue!.Value);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var reader = kernel.Attach(kernel.Members[0]);
        await reader.DeclareAndJoinAsync("work", ["work@1"], 1, FakeClock.Lease);
        var other = kernel.Attach(await Start(reader));
        if (watching) await Group(reader, "facts", ["work@1"], watches: true, members: other.Consumer);
        var sent = await reader.SendAdmittedAsync(Broadcast("work@1"));
        var retryAt = clock.NextDue!.Value + FakeClock.Retry;
        Task<Read?> first = null!, second = null!, pending = null!;
        await reader.SendAsync(new Message(null!, "shapeless"), new Probe(then: () =>
        {
            store.Refuse = true;
            first = reader.ReadAsync();
            second = reader.ReadAsync();
            pending = other.ReadAsync();
        })).WaitAsync(Patience.Token);
        await clock.UntilWaiting(retryAt, Patience.Token);
        async Task StillParked()
        {
            // A read queued by the preceding batch must run before the second unit.
            for (var i = 0; i < 2; i++)
            {
                using var unit = reader.BeginUnit();
                unit.Acknowledge(0);
                await unit.CommitAsync().WaitAsync(Patience.Token);
            }
            Assert.Equal(1, store.Refused);
            Assert.False(first.IsCompleted);
            Assert.False(second.IsCompleted);
        }
        await StillParked();
        await reader.Acknowledge(0).WaitAsync(Patience.Token);
        await StillParked();
        store.Refuse = false;
        var note = await reader.SendAdmittedAsync(Note(other.Consumer)).WaitAsync(Patience.Token);
        await StillParked();
        Assert.True(pending.IsCompleted);
        Assert.Equal(watching ? sent.Seq : note.Seq, (await pending)!.Message.Seq);
        var later = reader.ReadAsync();
        await StillParked();
        Assert.False(later.IsCompleted);
        clock.Now = retryAt;
        Assert.Equal(sent.Seq, (await first.WaitAsync(Patience.Token))!.Message.Seq);
        foreach (var read in new[] { second, later })
        {
            var next = await reader.SendAdmittedAsync(Note(reader.Consumer)).WaitAsync(Patience.Token);
            Assert.Equal(next.Seq, (await read.WaitAsync(Patience.Token))!.Message.Seq);
        }
    }

    [Fact]
    public async Task A_tick_the_record_refuses_is_tried_once_each_retry_span_while_a_send_is_tried_at_once()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var tester = await Tester(kernel);
        var c = await Start(tester);
        var handle = kernel.Attach(c);
        var due = clock.Now.AddSeconds(30);
        var timer = await tester.SendAsync(Note(c) with { Due = due });
        await clock.UntilWaiting(due, Patience.Token);
        store.Refuse = true;
        clock.Now = due;
        await clock.UntilWaiting(due + FakeClock.Retry, Patience.Token);
        Assert.Equal(1, store.Refused);
        clock.Now = due + FakeClock.Retry;
        await clock.UntilWaiting(due + 2 * FakeClock.Retry, Patience.Token);
        Assert.Equal(2, store.Refused);   // one attempt each wait, the timer overdue all along
        await Assert.ThrowsAsync<IOException>(() => tester.SendAsync(Note(c, "task-2")));   // no wait for a sender
        store.Refuse = false;
        clock.Now = due + 2 * FakeClock.Retry;
        Assert.Equal(timer.Seq, (await Next(handle)).Message.Seq);
        var soon = clock.Now + FakeClock.Retry / 5;   // inside the span: the batch written ended the wait
        var next = await tester.SendAsync(Note(c, "task-3") with { Due = soon });
        await clock.UntilWaiting(soon, Patience.Token);
        clock.Now = soon;
        Assert.Equal(next.Seq, (await Next(handle)).Message.Seq);
        Assert.Throws<ArgumentOutOfRangeException>(() => Microkernel.Open(inner, clock, Bench.Charter, TimeSpan.Zero, FakeClock.Lease));
        Assert.Throws<ArgumentOutOfRangeException>(() => Microkernel.Open(inner, clock, Bench.Charter, FakeClock.Retry, TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => Microkernel.Open(inner, TimeProvider.System, Bench.Charter, TimeSpan.MaxValue, FakeClock.Lease));   // past the system's timer
    }

    [Fact]
    public async Task A_fold_stops_at_the_declaration_across_gaps_without_reloading_the_kernel()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        store.RefuseLoad = true;
        var reader = kernel.Attach(kernel.Members[0]);
        Task<long> Declare() => reader.DeclareAndJoinAsync("history", ["work.opened@1"], fromStart: true);
        Task<Read?> Fold(long end) => reader.ReadThroughAsync("history", end).WaitAsync(Patience.Token);
        Assert.Null(await Fold(await Declare()));
        var first = await reader.SendAdmittedAsync(Broadcast("work.opened@1"));
        var pos = inner.Load().LastPos;
        var other = await reader.SendAdmittedAsync(Note(reader.Consumer));
        var last = inner.Load().LastPos;
        var end = await Declare();
        Assert.Equal(last, end);
        var live = await reader.SendAdmittedAsync(Broadcast("work.opened@1"));
        var read = await Fold(end);
        Assert.Equal((first.Seq, pos), (read!.Message.Seq, read.Pos));
        Assert.Null(await Fold(end));
        Assert.Equal(other.Seq, (await Next(reader)).Message.Seq);
        Assert.Equal(live.Seq, (await Next(reader)).Message.Seq);
    }

    [Fact]
    public async Task A_missing_refusal_message_stops_the_loop_instead_of_retrying_the_record()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner) { Found = new(long.MaxValue, Verdict.Denied) };
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var tester = kernel.Attach(kernel.Members[0]);
        var unit = tester.BeginUnit();
        unit.Send(Broadcast("fact@1") with { Key = "missing" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => unit.CommitAsync().WaitAsync(Patience.Token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Start(tester).WaitAsync(Patience.Token));
    }

    [Fact]
    public async Task A_fault_waking_callers_stops_the_loop_and_ends_the_unit_its_call_and_a_parked_read()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var tester = kernel.Attach(kernel.Members[0]);
        var reading = tester.ReadAsync();
        var unit = tester.BeginUnit();
        var call = unit.Call(Act(tester.Consumer));
        store.BreakWake = true;
        var commit = unit.CommitAsync();
        await kernel.DisposeAsync().AsTask().WaitAsync(Patience.Token);
        Assert.Null(await reading.WaitAsync(Patience.Token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => commit.WaitAsync(Patience.Token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => call.Answer.WaitAsync(Patience.Token));
        Assert.Single(inner.Load().Requests);
    }

    [Fact]
    public async Task A_kernel_that_cannot_read_back_its_record_or_what_a_read_took_stops_and_every_send_and_read_learns_it()
    {
        foreach (var taken in new[] { false, true })
        {
            using var inner = new SqliteStore(":memory:");
            var store = new Refusing(inner);
            await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
            var tester = await Tester(kernel);
            var c = await Start(tester);
            var reading = kernel.Attach(c).ReadAsync();
            if (taken)
            {
                store.RefuseGet = true;
                await tester.SendAsync(Note(c));   // written, then its read cannot read it back
            }
            else
            {
                store.Refuse = store.RefuseLoad = true;   // a batch refused, and the record cannot be read back to undo it
                await Assert.ThrowsAsync<IOException>(() => Start(tester).WaitAsync(Patience.Token));
                store.Refuse = store.RefuseLoad = false;
            }
            Assert.Null(await reading.WaitAsync(Patience.Token));
            var stopped = await Assert.ThrowsAsync<InvalidOperationException>(() => Start(tester).WaitAsync(Patience.Token));
            Assert.Contains("stopped", stopped.Message);
        }
    }

    [Fact]
    public async Task An_attachment_stays_the_kernels_until_its_reader_takes_it_comes_back_with_a_give_back_and_is_the_readers_once_taken()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var tester = await Tester(kernel);
        var (a, c) = (await Start(tester), await Start(tester));
        await Allow(tester, "write@1");
        await Group(tester, "files", ["write@*"], members: [c]);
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
        var tester = await Tester(kernel);
        var c = await Start(tester);
        var handleC = kernel.Attach(c);
        var (lost, late, left) = (new Probe(throws: true), new Probe(), new Probe());
        await tester.SendAsync(Broadcast("write@1"), lost).WaitAsync(Patience.Token);   // no group reads it: no one could take what goes beside it
        Assert.Equal(1, lost.Times);
        var shapeless = new Probe();
        Assert.Equal(Verdict.Denied, (await tester.SendAsync(new Message("write@1", null!), shapeless).WaitAsync(Patience.Token)).Verdict);
        Assert.Equal(1, shapeless.Times);
        var deadline = clock.Now.AddSeconds(30);
        await tester.SendAsync(About(c, "write@1", "task-2") with { Request = true, Deadline = deadline }, late).WaitAsync(Patience.Token);
        await tester.SendAsync(About(c, "write@1", "task-3"), left);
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
        var tester = await Tester(kernel);
        var handle = kernel.Attach(await Start(tester));
        await tester.SendAsync(Note(handle.Consumer));
        var taken = await Next(handle);
        var again = handle.ReadAsync();   // waits: nothing else is its to read
        var (shapeless, go) = (new Message(null!, "shapeless"), new ManualResetEventSlim());
        var stall = new Probe(then: () => go.Wait(Patience.Token));
        _ = tester.SendAsync(shapeless, stall);   // refused: what it carried is dropped on the loop once its batch is in, and holds the loop there
        await stall.Gone.WaitAsync(Patience.Token);
        var at = clock.Now.AddSeconds(30);
        _ = handle.GiveBack(taken.Receipt, at);   // the give-back and a send whose drop brings its time, in one batch: due once that batch is written
        _ = tester.SendAsync(shapeless, new Probe(then: () => clock.Now = at));
        go.Set();
        Assert.Equal(taken.Message.Seq, (await again.WaitAsync(Patience.Token))!.Message.Seq);   // read at its time, never left for the loop's nap
    }

    [Fact]
    public async Task A_call_returns_its_own_answer_or_the_kernels_word_and_nothing_of_it_is_the_callers_to_read()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, caller, reader) = await Callers(kernel);
        var (ending, other) = (await Start(tester), kernel.Attach(await Start(tester)));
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
        await tester.Acknowledge((await Next(tester)).Receipt, Said("refuse"));
        var released = caller.CallAsync(Act(reader.Consumer, "task-3") with { Kind = "held@1" });
        await tester.Acknowledge((await Next(tester)).Receipt, Said("once"));
        await reader.Acknowledge((await Next(reader)).Receipt, Answered());
        var orphaned = caller.CallAsync(Act(ending));
        await tester.SendAsync(Verb(Kinds.ConsumerEnd, new { consumer = ending }));
        var leaving = kernel.Attach(await Start(tester));
        var cut = leaving.CallAsync(Act(reader.Consumer, "task-5"));   // its own consumer ends while it waits
        await tester.SendAsync(Verb(Kinds.ConsumerEnd, new { consumer = leaving.Consumer }));
        var deadline = clock.Now.AddSeconds(30);
        var late = caller.CallAsync(Act(reader.Consumer, "task-4") with { Deadline = deadline });
        await clock.UntilWaiting(deadline, Patience.Token);
        clock.Now = deadline;
        var words = (await Task.WhenAll(held, released, orphaned, cut, late).WaitAsync(Patience.Token)).Select(r => (r.Word, r.Reply is null));
        Assert.Equal([(Kinds.Refused, true), (null, false), (Kinds.Ended, true), (Kinds.Interrupted, true), (Kinds.TimedOut, true)], words);
        var about = await Next(caller);
        Assert.Equal(("done@1", (long?)act.Message.Seq), (about.Message.Message.Kind, about.Message.Message.Re));
        await Nothing(tester, caller);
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
    public async Task A_refused_withdrawal_keeps_the_last_caller_and_take_until_the_retry_commits()
    {
        using var inner = new SqliteStore(":memory:");
        var store = new Refusing(inner);
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, maker, reader) = await Callers(kernel);
        using var stop = new CancellationTokenSource();
        using var unit = maker.BeginUnit();
        var (_, answer) = unit.Call(Act(reader.Consumer), cancel: stop.Token);
        await unit.CommitAsync().WaitAsync(Patience.Token);
        var taken = await Next(reader);
        store.Refuse = true;
        stop.Cancel();
        await reader.Acknowledge(0).WaitAsync(Patience.Token);
        Assert.Equal(1, store.Refused);
        Assert.False(answer.IsCompleted);
        clock.Now += FakeClock.Retry;
        await clock.UntilWaiting(clock.Now + FakeClock.Retry, Patience.Token);
        store.Refuse = false;
        await tester.SendAdmittedAsync(Broadcast("other@1")).WaitAsync(Patience.Token);
        Assert.Equal(2, store.Refused);
        Assert.False(answer.IsCompleted || taken.Ended.IsCancellationRequested);
        Assert.Null(store.Ending(taken.Message.Seq));
        clock.Now += FakeClock.Retry;
        Assert.Equal(Kinds.Ended, (await answer.WaitAsync(Patience.Token)).Word);
        Assert.True(taken.Ended.IsCancellationRequested);
        Assert.Equal(Kinds.Ended, store.Ending(taken.Message.Seq)?.Word);
    }

    [Fact]
    public async Task A_take_ended_by_its_callers_withdrawal_fires_the_readers_token_and_an_answer_written_first_wins()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, clock, Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        var (tester, caller, reader) = await Callers(kernel);
        using var stop = new CancellationTokenSource();
        var request = Act(reader.Consumer, "task-2") with { Key = "last" };
        var withdrawn = caller.CallAsync(request, cancel: stop.Token);
        var taken = await Next(reader);
        var joined = tester.CallAsync(request);
        stop.Cancel();
        Assert.Equal(Kinds.Ended, (await withdrawn.WaitAsync(Patience.Token)).Word);
        await Fired(taken.Ended);
        Assert.Equal(Kinds.Ended, (await joined.WaitAsync(Patience.Token)).Word);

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
        await Nothing(tester, reader);   // the notices that ended its takes were the kernel's to read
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
    sealed class Refusing(IStore inner, Action? firstRefusal = null) : IStore
    {
        int refused;
        public bool Refuse, RefuseLoad, RefuseGet, RefuseReplay, CloseOnFailure, BreakWake;
        public Sent? Found { get; init; }
        public int Refused => Volatile.Read(ref refused);
        public int Written { get; private set; }
        public Changes? Last { get; private set; }
        public Loaded Load() => RefuseLoad ? throw new IOException("the disk is gone") : inner.Load();
        public Sent? Find(string key) => Found ?? inner.Find(key);
        public Answer? Ending(long seq) => inner.Ending(seq);
        public IReadOnlyList<(long Pos, long Seq, string Kind)> Broadcasts(IReadOnlyCollection<Group> watches) =>
            RefuseReplay ? throw new IOException("the replay failed") : inner.Broadcasts(watches);
        public void Commit(Changes changes)
        {
            if (Refuse)
            {
                if (Interlocked.Increment(ref refused) == 1) firstRefusal?.Invoke();
                throw new IOException("the disk is full");
            }
            try { inner.Commit(changes); }
            catch when (CloseOnFailure)
            {
                inner.Dispose();
                throw;
            }
            Last = changes;
            Written++;
            if (BreakWake) changes.Answers.Add(default);
        }
        public Stored? Get(long seq) => RefuseGet ? throw new IOException("the disk is gone") : inner.Get(seq);
        public void Dispose() { }
    }
}
