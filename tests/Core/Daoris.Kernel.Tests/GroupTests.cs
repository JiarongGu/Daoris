using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

/// <summary>Groups (D26, note 40): a broadcast is read by each group that reads its kind, one member of a taking group taking it, under the group's limit
/// and lease; a watching group reads past its cursor and takes nothing.</summary>
public sealed class GroupTests
{
    static Message Request(Message m, DateTimeOffset deadline) => m with { Request = true, Deadline = deadline };

    static Message FromStart() => Verb(Kinds.GroupCreate, new { name = "history", kinds = new[] { "work.*" }, watches = true, fromStart = true });

    [Fact]
    public void An_ending_removes_work_but_preserves_the_admission_for_live_and_replayed_watches()
    {
        var b = new Bench();
        b.Group("workers", ["work.*"]);
        var observer = b.Start();
        b.Send(b.Tester, FromStart());
        b.Join("history", observer);
        var sent = b.Send(b.Tester, Request(Broadcast("work.task@1"), b.Now.AddSeconds(1)));
        b.Pass(TimeSpan.FromSeconds(2));
        Assert.Empty(b.Waiting("workers"));
        Assert.Equal(sent.Seq, b.Read(observer)?.Seq);
        b.Send(b.Tester, FromStart());
        Assert.Equal(sent.Seq, b.Read(observer)?.Seq);
        b.WithRecord(store => Assert.DoesNotContain(store.Load().Admitted, r => r.Seq == sent.Seq));
    }

    [Fact]
    public void A_held_message_no_taking_group_asks_is_refused()
    {
        var b = new Bench(asks: false);
        var (a, c) = (b.Start(), b.Start());
        b.Policy(Rule(Effect.Allow, "*"), Rule(Effect.Ask, "other@1"));
        b.Group("watchers", [Kinds.Ask], watches: true);
        Assert.Equal(Verdict.Denied, b.Send(a, About(c, "other@1", "t")).Verdict);   // a watching group answers nothing
        Assert.Empty(b.Asks);
    }

    [Fact]
    public void A_direct_notice_has_no_take_writes_and_leaves_nothing_to_resume()
    {
        var b = new Bench();
        b.Send(b.Tester, About(b.Tester, "notice@1"));
        var read = b.Step(new Command.Read(b.Tester));
        Assert.True(read.Changes.Empty);
        Assert.True(b.Step(new Command.Ack(b.Tester, read.Took!.Receipt)).Changes.Empty);
        b.Send(b.Tester, About(b.Tester, "wake@1"));
        b.Read(b.Tester);
        b.WithRecord(store => Assert.Empty(store.Load().Takes));
        b.Reopen();
        Assert.Empty(b.S.Takes);
    }

    [Fact]
    public void A_watch_from_the_start_reads_its_kinds_in_order_then_follows_new_broadcasts()
    {
        var b = new Bench(asks: false);
        var first = b.Send(b.Tester, Broadcast("work.opened@1")).Seq;
        b.Send(b.Tester, Broadcast("note@1"));
        var second = b.Send(b.Tester, Broadcast("work.closed@1")).Seq;
        b.Send(b.Tester, FromStart());
        b.Join("history", b.Tester);
        Assert.False(b.S.Awaits(first));   // a watch alone never keeps an attachment waiting
        var read = b.Step(new Command.Read(b.Tester));
        Assert.Equal(first, read.Took!.Seq);
        Assert.Equal(read.Took.Pos, b.S.Groups["history"].Cursor);
        Assert.True(read.Changes.Empty);
        b.WithRecord(store => Assert.Empty(store.Load().Admitted));
        Assert.Equal((second, null), (b.Read(b.Tester)?.Seq, b.Read(b.Tester)));
        var next = b.Send(b.Tester, Broadcast("work.opened@1")).Seq;
        Assert.Equal(next, b.Read(b.Tester)?.Seq);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_empty_watch_keeps_its_cursor_without_queuing_broadcasts(bool fromStart)
    {
        var b = new Bench(asks: false);
        if (fromStart) b.Send(b.Tester, FromStart());
        else b.Group("history", ["work.*"], watches: true);
        var reader = b.Start();
        b.Join("history", reader);
        long Send() => b.Send(b.Tester, Broadcast("work.part@1")).Seq;
        Assert.Equal(Send(), b.Read(reader)?.Seq);
        var pending = Send();
        if (fromStart) b.Send(b.Tester, Verb(Kinds.GroupLeave, new { group = "history", consumer = reader }));
        else b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = reader }));
        var missed = Send();
        Assert.Empty(b.Waiting("history"));

        b.Join("history", b.Tester);
        Assert.Equal([pending, missed], b.Waiting("history"));
    }

    [Fact]
    public async Task A_reader_restarting_in_the_same_kernel_reads_from_the_start_at_each_declaration()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, new FakeClock(), Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        long? first = null;
        for (var i = 0; i < 2; i++)
        {
            await using var reader = kernel.Attach(kernel.Members[0]);
            await reader.DeclareAndJoinAsync("history", ["work.*"], fromStart: true);
            var sent = await reader.SendAdmittedAsync(Broadcast("work.opened@1"));
            first ??= sent.Seq;
            Assert.Equal(first, (await reader.ReadAsync().WaitAsync(Patience.Token))?.Message.Seq);
        }
    }

    [Fact]
    public void A_read_in_the_batch_declaring_a_watch_waits_for_the_earlier_broadcasts()
    {
        var b = new Bench(asks: false);
        var first = b.Send(b.Tester, Broadcast("work.opened@1")).Seq;
        b.Send(b.Tester, FromStart());
        b.Join("history", b.Tester);
        b.Read(b.Tester);
        var read = b.Step(new Command.Send(b.Tester, FromStart()), new Command.Send(b.Tester, Broadcast("work.closed@1")), new Command.Read(b.Tester));
        Assert.Null(read.Took);
        Assert.Equal(first, b.Read(b.Tester)?.Seq);
    }

    [Fact]
    public async Task A_default_taking_group_omits_the_start_flag_from_its_declaration()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, new FakeClock(), Bench.Charter, FakeClock.Retry, FakeClock.Lease);
        await using var reader = kernel.Attach(kernel.Members[0]);
        await reader.DeclareAndJoinAsync("team", ["work.*"], 1, FakeClock.Lease).WaitAsync(Patience.Token);
        var declaration = Enumerable.Range(1, (int)store.Load().LastSeq).Select(i => store.Get(i)!.Message).Single(m => m.Kind == Kinds.GroupCreate);
        Assert.DoesNotContain("startAtCommit", declaration.Body);
    }

    [Fact]
    public void Groups_start_at_the_end_and_keep_their_watch_and_take_rules_across_declarations()
    {
        var b = new Bench();
        b.Send(b.Tester, Broadcast("work.opened@1"));
        b.Group("history", ["work.*"], watches: true);
        b.Join("history", b.Tester);
        Assert.Null(b.Read(b.Tester));
        Assert.Equal(Verdict.Denied, b.Send(b.Tester, FromStart()).Verdict);
        b.Group("watch", ["work.*"], watches: true, startAtCommit: true, expected: Verdict.Denied);
        b.Group("team", ["work.*"], startAtCommit: true);
        b.Reopen();
        b.Group("team", ["work.*"], expected: Verdict.Denied);
    }

    [Fact]
    public void One_message_read_by_two_groups_of_three_members_each_is_taken_exactly_twice_once_in_each()
    {
        var b = new Bench();
        b.Policy(Rule(Effect.Allow, "*"));
        var members = Enumerable.Range(0, 6).Select(_ => b.Start()).ToList();
        b.Group("reviewers", ["work.*"]);
        b.Group("auditors", ["work.review@1"]);
        foreach (var (member, i) in members.Select((m, i) => (m, i))) Assert.Equal(Verdict.Admitted, b.Join(i < 3 ? "reviewers" : "auditors", member).Verdict);
        var work = b.Send(b.Tester, Broadcast("work.review@1")).Seq;
        var takes = members.Select(b.Read).ToList();
        Assert.Equal([work, work], takes.OfType<Take>().Select(t => t.Seq));
        Assert.Equal((1, 1), (takes[..3].Count(t => t is not null), takes[3..].Count(t => t is not null)));   // one member of each group
        foreach (var take in takes.OfType<Take>()) Assert.Equal(Verdict.Admitted, b.Ack(take.Taker, take.Receipt).Verdict);
        Assert.All(members, member => Assert.Null(b.Read(member)));   // acknowledged in each group: read by no one again
    }

    [Fact]
    public void A_group_with_no_members_keeps_its_work_for_its_next_member_and_whoever_takes_a_request_answers_it()
    {
        var b = new Bench();
        b.Policy(Rule(Effect.Allow, "*"));
        var (a, first, next) = (b.Start(), b.Start(), b.Start());
        b.Group("reviewers", ["work.*"], limit: 2);
        b.Join("reviewers", first);
        var held = b.Take(first, b.Send(a, Broadcast("work.review@1")).Seq);
        Assert.Equal(Verdict.Admitted, b.Send(b.Tester, Verb(Kinds.GroupLeave, new { group = "reviewers", consumer = first })).Verdict);
        var request = b.Send(a, Request(Broadcast("work.review@1", "task-2"), b.Now.AddMinutes(5))).Seq;
        Assert.Null(b.Read(first));   // left: it takes nothing new
        Assert.Equal(Verdict.Admitted, b.Ack(first, held).Verdict);   // what it held stays its to acknowledge
        b.Join("reviewers", next);
        Assert.Equal(Verdict.Admitted, b.Reply(next, request).Verdict);
        Assert.Equal("finished", b.Outcome(request));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_ended_group_refuses_what_nothing_else_reads_and_frees_its_name(bool startAtCommit)
    {
        var b = new Bench(asks: false);
        b.Policy(Rule(Effect.Allow, "*"));
        var (maker, member, other) = (b.Start(), b.Start(), b.Start());
        b.Group("garden", ["act.*"], limit: 3, startAtCommit: startAtCommit);
        b.Group("beds", ["act.bed@1"]);
        b.Join("garden", member);
        b.Join("beds", other);
        long Ask(string kind) => b.Send(maker, Request(Broadcast(kind), b.Now.AddHours(1))).Seq;
        var taken = Ask("act.water@1");
        var receipt = b.Take(member, taken);
        b.Step(new Command.GiveBack(member, b.Take(member, b.Send(maker, Broadcast("act.grew@1")).Seq), b.Now.AddMinutes(1)));
        var (waiting, shared) = (Ask("act.water@1"), Ask("act.bed@1"));

        Assert.Equal(Verdict.Admitted, b.Send(b.Tester, Verb(Kinds.GroupEnd, new { group = "garden" })).Verdict);

        // Only what had started may have happened.
        Assert.Equal((startAtCommit ? Kinds.Refused : Kinds.Interrupted, null), (b.All.Closed[taken].Word, b.All.Closed[taken].Reply));
        Assert.Equal((Kinds.Refused, "no taking group reads act.water@1"), (b.All.Closed[waiting].Word, b.All.Closed[waiting].Reason));
        Assert.Equal(Verdict.Denied, b.Ack(member, receipt, Done()).Verdict);
        Assert.Equal(Verdict.Unread, b.Send(maker, Request(Broadcast("act.water@1"), b.Now.AddHours(1))).Verdict);
        Assert.Equal(Verdict.Admitted, b.Reply(other, shared).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(b.Tester, Verb(Kinds.GroupEnd, new { group = "garden" })).Verdict);
        b.Reopen();
        Assert.False(b.S.Groups.ContainsKey("garden"));
        b.Group("garden", ["act.*", "weather.*"]);   // another subscription under the same name, from here on
        b.Reopen();
        Assert.Equal<string>(["act.*", "weather.*"], b.S.Groups["garden"].Kinds.AsEnumerable());
        Assert.Empty(b.Waiting("garden"));
    }

    [Fact]
    public void While_a_reader_is_away_requests_only_it_could_take_are_refused_and_its_plain_work_waits_for_it()
    {
        var b = new Bench(asks: false);
        b.Policy(Rule(Effect.Allow, "*"));
        var (maker, service, other) = (b.Start(), b.Start(), b.Start());
        void Declare(long by, string name, params string[] kinds)
        {
            Assert.Equal(Verdict.Admitted, b.Send(by, Verb(Kinds.GroupCreate, new { name, kinds, limit = 1, lease = 60_000 })).Verdict);
            Assert.Equal(Verdict.Admitted, b.Join(name, by, by).Verdict);
        }
        Declare(service, "garden", "act.*");
        Declare(b.Start(from: service), "shed", "tool.*");   // a consumer it opened goes with it
        Declare(other, "beds", "act.bed@1");
        Sent Ask(string kind) => b.Send(maker, Request(Broadcast(kind), b.Now.AddHours(1)));
        var (water, spade, bed) = (Ask("act.water@1").Seq, Ask("tool.spade@1").Seq, Ask("act.bed@1").Seq);
        var grew = b.Send(maker, Broadcast("act.grew@1")).Seq;

        Assert.Equal(Verdict.Admitted, b.Send(b.Tester, Verb(Kinds.ConsumerAway, new { consumer = service, reason = "out of seed" })).Verdict);
        static string Why(string kind) => $"no one reads {kind} now: out of seed";
        foreach (var (seq, kind) in new[] { (water, "act.water@1"), (spade, "tool.spade@1") })
            Assert.Equal((Kinds.Refused, Why(kind), "unread"), (b.All.Closed[seq].Word, b.All.Closed[seq].Reason, b.Outcome(seq)));
        var late = Ask("act.water@1");
        Assert.Equal((Verdict.Unread, Why("act.water@1")), (late.Verdict, late.Reason));
        Assert.Equal(Verdict.Admitted, b.Reply(other, bed).Verdict);

        // It reads again. What it had yet to begin and nobody waits on is still there, and requests reach it.
        Assert.Equal(grew, b.Read(service)!.Seq);
        Assert.Equal(Verdict.Admitted, Ask("act.water@1").Verdict);
    }

    [Fact]
    public void Ending_the_group_that_answers_asks_refuses_what_they_hold()
    {
        var b = new Bench();
        var sender = b.Start();
        b.Policy(Rule(Effect.Ask, "note@1"));
        var held = b.Send(sender, Broadcast("note@1")).Seq;
        Assert.Single(b.Asks);
        b.Send(b.Tester, Verb(Kinds.GroupEnd, new { group = "asks" }));
        Assert.Equal("refused", b.Outcome(held));
        Assert.Empty(b.S.Held);
        Assert.Empty(b.S.Requests);
    }

    [Fact]
    public void At_a_limit_of_one_a_given_back_message_holds_the_group_until_its_time_and_a_wider_limit_reads_past_it()
    {
        foreach (var limit in new[] { 1, 2 })
        {
            var b = new Bench();
            b.Policy(Rule(Effect.Allow, "*"));
            var (c, d) = (b.Start(), b.Start());
            b.Group("queue", ["work.*"], limit);
            b.Join("queue", c);
            b.Join("queue", d);
            var (first, second) = (b.Send(b.Tester, Broadcast("work.run@1")).Seq, b.Send(b.Tester, Broadcast("work.run@1", "task-2")).Seq);
            b.Step(new Command.GiveBack(c, b.Take(c, first), b.Now.AddMinutes(3)));
            var early = b.Read(d)?.Seq;
            b.Now += TimeSpan.FromMinutes(3);
            var again = b.Read(c)!;
            Assert.Equal((limit == 1 ? null : (long?)second, first, 2), (early, again.Seq, again.Attempt));   // given back, it comes before newer ones
            b.Ack(c, again.Receipt);
            if (limit == 1) Assert.Equal(second, b.Read(d)!.Seq);
        }
    }

    [Fact]
    public void A_committed_start_refuses_give_back_but_can_still_finish()
    {
        var b = new Bench();
        b.Group("work", ["work@1"], startAtCommit: true);
        b.Join("work", b.Tester);
        var receipt = b.Take(b.Tester, b.Send(b.Tester, Request(Broadcast("work@1"), b.Now + FakeClock.Lease)).Seq);
        b.Step(new Command.Start(b.Tester, receipt));
        Assert.Equal(Verdict.Denied, b.Step(new Command.GiveBack(b.Tester, receipt, b.Now)).Sent!.Verdict);
        Assert.Equal(Verdict.Admitted, b.Ack(b.Tester, receipt, Done()).Verdict);
    }

    [Fact]
    public void A_group_that_starts_at_take_records_the_start_even_if_another_group_took_the_request_first()
    {
        var b = new Bench();
        var other = b.Start();
        b.Group("reviewers", ["work.*"], startAtCommit: true);
        b.Group("auditors", ["work.*"]);
        b.Join("reviewers", b.Tester);
        b.Join("auditors", other);
        var request = b.Send(b.Tester, Request(Broadcast("work.review@1"), b.Now.AddMinutes(5))).Seq;
        b.Take(b.Tester, request);
        b.Take(other, request);
        Assert.Equal(["allowed", "taken", "started"], b.All.Decisions.Where(d => d.Seq == request).Select(d => d.Outcome));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_request_two_taking_groups_read_is_untaken_only_once_no_take_holds_it(bool loseTaker)
    {
        var b = new Bench();
        b.Policy(Rule(Effect.Allow, "*"));
        var (a, c, d) = (b.Start(), b.Start(), b.Start());
        b.Group("reviewers", ["work.*"]);
        b.Group("auditors", ["work.*"], startAtCommit: loseTaker);
        b.Join("reviewers", c);
        b.Join("auditors", d);
        var request = b.Send(a, Request(Broadcast("work.review@1"), b.Now.AddMinutes(5))).Seq;
        var (first, second) = (b.Take(c, request), b.Take(d, request));
        string Said() => string.Join(", ", b.All.Decisions.Where(x => x.Seq == request).Select(x => x.Outcome));
        b.Step(new Command.GiveBack(c, first, b.Now));
        b.Pass(TimeSpan.FromMinutes(5));
        Assert.Equal("allowed, started", Said());   // the other taker holds it: still taken, so its deadline no longer ends it
        b.Step(loseTaker ? new Command.Cut(d, [second], []) : new Command.GiveBack(d, second, b.Now));
        b.Pass(TimeSpan.Zero);
        Assert.Equal(("allowed, started, given_back", (long?)request), (Said(), b.Told(a, Kinds.TimedOut).Single().Message.Re));   // no take holds it: untaken
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Losing_a_taker_interrupts_started_takes_and_returns_only_the_unstarted_groups_reading(bool startAtCommit)
    {
        foreach (var way in new[] { "end", "detach", "lapse", "open" })
        {
            var b = new Bench();
            b.Policy(Rule(Effect.Allow, "*"));
            var (a, c) = (b.Start(), b.Start());
            var other = way == "detach" ? c : b.Start(from: c);   // the second group's take a helper's, which ends with c, save where c's handle detaches
            b.Group("reviewers", ["work.*"], limit: 2, startAtCommit: startAtCommit);
            b.Group("auditors", ["work.review@1"]);
            b.Group("archive", ["work.task@1"]);
            b.Group("index", ["work.*"], limit: 2, startAtCommit: true);
            b.Join("reviewers", c);
            b.Join("auditors", other);
            var (own, shared, task) = (b.Send(a, Request(About(c, "work.review@1"), b.Now.AddMinutes(5))).Seq,   // a request about its taker
                b.Send(a, Request(Broadcast("work.review@1"), b.Now.AddMinutes(5))).Seq,   // a request two groups read
                b.Send(a, Broadcast("work.task@1")).Seq);   // and a group's message that is no request
            foreach (var taker in new[] { c, c, c, other }) b.Read(taker);
            if (startAtCommit)
                foreach (var take in b.S.Takes.Values.Where(t => t.Group == "reviewers"))
                    Assert.Equal(Verdict.Admitted, b.Step(new Command.Start(c, take.Receipt)).Sent!.Verdict);
            b.Join("index", c);
            Assert.Equal(shared, b.Read(c)?.Seq);
            var lost = b.Read(c)!;
            b.Now += way == "lapse" ? FakeClock.Lease : TimeSpan.Zero;
            var changes = way switch
            {
                "end" => b.Step(new Command.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = c }))).Changes,
                "detach" => b.Step(new Command.Cut(c, [.. b.S.Takes.Keys], [])).Changes,
                "lapse" => b.Step(new Command.Tick()).Changes,   // every lease lapses in one tick
                _ => b.Reopen(),   // the kernel stopped and opened again
            };
            if (way == "open" && startAtCommit)
            {
                Assert.Equal(task, Assert.Single(b.S.Takes.Values).Seq);
                b.Now += FakeClock.Lease;
                changes.Add(b.Step(new Command.Tick()).Changes);
            }
            var told = changes.Messages.Select(m => m.Message).Where(m => m.Kind is Kinds.Interrupted or Kinds.Ended).ToList();
            Assert.Equal([own, shared], told.Where(m => m.About == a).Select(m => m.Re!.Value).Order());   // its maker told of each request
            Assert.DoesNotContain(told, m => m.About is null);
            Assert.DoesNotContain(told, m => m.Kind == Kinds.Ended);   // its takes went together: no taker is told another's end
            Assert.Equal(["interrupted", "interrupted", "interrupted"], new[] { own, shared, task }.Select(b.Outcome));
            Assert.Contains("reviewers", b.All.Decisions.Last(d => d.Seq == task).Error!);   // what is no request names its group
            var next = b.Start();
            b.Join("reviewers", next);
            b.Join("archive", next);
            Assert.Equal((task, null), (b.Read(next)?.Seq, b.Read(next)));   // another group reads its own, and its group never reads it again
            b.Join("index", next);
            var again = b.Read(next);
            Assert.Equal((task, lost.Pos, 2), (again?.Seq, again?.Pos, again?.Attempt));
            Assert.NotEqual(lost.Receipt, again!.Receipt);
            Assert.Equal(Verdict.Admitted, b.Ack(next, again.Receipt).Verdict);
            Assert.Null(b.Read(next));
        }
    }

    [Fact]
    public void Only_the_successor_the_gate_allows_can_rejoin_an_asked_request_or_resume_its_group()
    {
        var b = new Bench();
        long Agent(string session) => b.Send(b.Tester, Verb(Kinds.ConsumerOpen, new { attrs = new { session } })).Made!.Value;
        b.Group("team", ["work.*"], startAtCommit: true);
        var (maker, reader) = (Agent("one"), Agent("two"));
        b.Join("team", reader);
        b.Policy(Rule(Effect.Allow, "work.*"));
        var request = Request(Broadcast("work.review@1"), b.Now.AddHours(1)) with { Key = "q" };
        var seq = b.Send(maker, request).Seq;
        var original = b.Take(reader, seq);
        b.Step(new Command.Start(reader, original));
        b.Reopen();
        var (next, worker) = (Agent("one"), Agent("two"));
        var different = new Test("consumer.session", Op.Ne, Other: "msg.previous.session");
        b.Policy(Rule(Effect.Allow, "*"), Rule(Effect.Ask, "work.*"), Rule(Effect.Deny, "kernel.take.resume", different),
            Rule(Effect.Deny, "kernel.request.rehome", different));
        var resume = Verb("kernel.take.resume", new { group = "team", seq });
        Assert.Equal(Verdict.Denied, b.Send(next, resume).Verdict);
        Assert.Equal(Verdict.Denied, b.Send(worker, request).Verdict);
        Assert.Equal(maker, b.S.Requests[seq].Maker);
        Assert.Equal(seq, b.Send(next, request).Seq);
        Assert.Equal(next, b.S.Requests[seq].Maker);
        Assert.Empty(b.Asks);
        b.Join("team", next);
        Assert.Null(b.Read(next));
        Assert.Equal(Verdict.Denied, b.Ack(reader, original, Done()).Verdict);
        var resumed = b.Send(worker, resume);
        Assert.Equal(Verdict.Admitted, resumed.Verdict);
        Assert.Equal(Verdict.Denied, b.Send(worker, resume).Verdict);
        Assert.Equal(Verdict.Admitted, b.Send(next, Verb(Kinds.Withdraw, new { seq })).Verdict);
        Assert.Equal(seq, b.Told(worker, Kinds.Ended).Single().Message.Re);
        Assert.Equal(Verdict.Denied, b.Ack(worker, resumed.Made!.Value, Done()).Verdict);
    }

    [Fact]
    public void Withdrawal_clears_the_new_readers_queue_after_a_direct_resume_and_give_back()
    {
        var b = new Bench();
        var request = Request(About(b.Tester, "work@1"), b.Now.AddHours(1)) with { Key = "q" };
        var seq = b.Send(b.Tester, request).Seq;
        b.Take(b.Tester, seq);
        b.Reopen();
        b.Send(b.Tester, request);
        b.Policy(Rule(Effect.Allow, Kinds.TakeResume));
        var reader = b.Start();
        var receipt = b.Send(reader, Verb(Kinds.TakeResume, new { seq })).Made!.Value;
        b.Step(new Command.GiveBack(reader, receipt, b.Now));
        Assert.Equal(seq, Assert.Single(b.Unread(reader)));
        b.Send(b.Tester, Verb(Kinds.Withdraw, new { seq }));
        Assert.Null(b.Read(reader));
    }

    [Fact]
    public void Expiry_of_a_hold_ends_the_pending_resume_and_its_approval()
    {
        var b = new Bench();
        var seq = b.Send(b.Tester, Request(About(b.Tester, "work@1"), b.Now.AddHours(2)) with { Key = "q" }).Seq;
        b.Take(b.Tester, seq);
        b.Reopen();
        var resume = b.Step(new Command.Send(b.Start(), Verb(Kinds.TakeResume, new { seq }), Call: true));
        Assert.Equal(Verdict.Held, resume.Sent!.Verdict);
        b.Pass(FakeClock.Lease);
        Assert.Equal(Kinds.Interrupted, b.All.Closed[seq].Word);
        Assert.Equal(Kinds.Ended, Assert.Single(b.All.Answers, a => a.Answer.Seq == resume.Sent.Seq).Answer.Word);
        Assert.Empty(b.Waiting("asks"));
    }

    [Fact]
    public void Each_group_holds_its_own_start_and_one_unclaimed_lease_interrupts_the_question()
    {
        var b = new Bench();
        var lease = FakeClock.Lease / 2;
        foreach (var name in new[] { "a", "b" })
        {
            b.Group(name, ["work.*"], lease: lease, startAtCommit: true);
            b.Join(name, b.Tester);
        }
        var request = Request(Broadcast("work.review@1"), b.Now + lease) with { Key = "q" };
        var seq = b.Send(b.Tester, request).Seq;
        for (var i = 0; i < 2; i++)
            b.Step(new Command.Start(b.Tester, b.Read(b.Tester)!.Receipt));
        b.Now += FakeClock.Lease;
        b.Reopen();
        b.Pass(lease / 2);
        b.Reopen();
        Assert.Equal(2, b.S.Takes.Count);
        b.Send(b.Tester, request);
        Assert.Equal(Verdict.Admitted, b.Send(b.Tester, Verb("kernel.take.resume", new { group = "b", seq })).Verdict);
        b.Pass(lease / 2);
        Assert.Equal(seq, b.Told(b.Tester, Kinds.Interrupted).Single().Message.Re);
        Assert.Equal("b", Assert.Single(b.S.Takes.Values).Group);
    }

    [Fact]
    public void An_interruption_at_open_leaves_no_hold_in_another_group_for_the_ended_request()
    {
        var b = new Bench();
        foreach (var name in new[] { "a", "b" })
        {
            b.Group(name, ["work.*"], startAtCommit: name == "a");
            b.Join(name, b.Tester);
        }
        var seq = b.Send(b.Tester, Request(Broadcast("work.review@1"), b.Now.AddHours(1)) with { Key = "q" }).Seq;
        b.Step(new Command.Start(b.Tester, b.Read(b.Tester)!.Receipt));
        b.Read(b.Tester);
        b.Reopen();
        Assert.Equal(Kinds.Interrupted, b.All.Closed[seq].Word);
        Assert.Empty(b.S.Takes);
    }

    [Fact]
    public void An_untaken_keyed_request_survives_an_open_but_ends_with_its_new_maker()
    {
        var b = new Bench();
        b.Group("team", ["work.*"], startAtCommit: true);
        var request = Request(Broadcast("work.review@1"), b.Now.AddHours(1)) with { Key = "q" };
        var seq = b.Send(b.Tester, request).Seq;
        b.Reopen();
        var maker = b.Start();
        b.Policy(Rule(Effect.Allow, "*"));
        Assert.Equal(seq, b.Send(maker, request).Seq);
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = maker }));
        Assert.Empty(b.Waiting("team"));
        Assert.Equal(Kinds.Ended, b.All.Closed[seq].Word);
    }

    [Fact]
    public void A_callers_call_ends_with_the_answer_and_never_with_the_notice_of_its_own_losing_take()
    {
        var b = new Bench();
        b.Policy(Rule(Effect.Allow, "*"));
        var (c, d) = (b.Start(), b.Start());
        b.Group("mine", ["work.*"]);
        b.Group("theirs", ["work.*"]);
        b.Join("mine", c);
        b.Join("theirs", d);
        var call = b.Step(new Command.Send(c, Request(Broadcast("work.review@1"), b.Now.AddMinutes(5)), Call: true)).Sent!.Seq;
        b.Take(c, call);   // the caller takes its own broadcast in its group
        var answer = b.Reply(d, call);   // and the other group answers it first
        Assert.Equal((long?)call, b.Told(c, Kinds.Ended).Single().Message.Re);   // the losing take's notice, its taker's
        var ended = b.All.Answers.Single(a => a.Answer.Seq == call).Answer;
        Assert.Equal(((long?)answer.Seq, (string?)null), (ended.Reply?.Seq, ended.Word));
    }

    [Fact]
    public void A_live_object_held_or_scheduled_is_refused_ambiguous_at_its_admission_where_a_second_taking_group_now_reads_its_kind()
    {
        var b = new Bench();
        b.Policy(Rule(Effect.Allow, "*"), Rule(Effect.Ask, "write@1", new Test("msg.subject", Op.Eq, Value.Of("held"))));
        var a = b.Start();
        b.Group("files", ["write@*"]);
        Sent Carried(Message m) => b.Step(new Command.Send(a, m, Attached: true)).Sent!;
        var (held, timer) = (Carried(Broadcast("write@1", "held")), Carried(Broadcast("write@1", "later") with { Due = b.Now.AddMinutes(1) }));
        Assert.Equal((Verdict.Held, Verdict.Scheduled), (held.Verdict, timer.Verdict));   // one taking group reads its kind as it is sent
        b.Group("copies", ["write@*"]);
        b.Answer(b.Tester, b.Asks.Single().Seq, "once");
        b.Pass(TimeSpan.FromMinutes(1));
        Assert.Equal(["ambiguous", "ambiguous"], new[] { held.Seq, timer.Seq }.Select(b.Outcome));
        Assert.Equal(2, b.Told(a, Kinds.Refused).Count());
    }

    [Fact]
    public void A_request_no_taking_group_reads_ends_unread_and_any_other_broadcast_no_group_reads_is_recorded_only()
    {
        var b = new Bench();
        b.Policy(Rule(Effect.Allow, "*"));
        var a = b.Start();
        b.Group("patrol", ["work.*"], watches: true);
        var request = b.Send(a, Request(Broadcast("work.review@1"), b.Now.AddMinutes(5)));
        Assert.Equal((Verdict.Unread, "unread"), (request.Verdict, b.Outcome(request.Seq)));   // a watching group takes nothing
        var caught = b.Send(a, Broadcast("tool.edit@1"));   // a kind no group reads, a watching one either: an act carried out where it was caught
        Assert.Equal((Verdict.Admitted, "allowed"), (caught.Verdict, b.Outcome(caught.Seq)));   // its verdict its permit
        Assert.All(b.S.Groups.Keys, g => Assert.DoesNotContain(caught.Seq, b.Waiting(g)));   // and no group can read it
        Assert.Empty(b.S.Requests);
    }

    [Fact]
    public void A_join_a_rule_refuses_reads_nothing()
    {
        var b = new Bench();
        b.Policy(Rule(Effect.Allow, "*"), Rule(Effect.Deny, Kinds.GroupJoin, new Test("msg.kinds", Op.Has, Value.Of("secret.*"))));
        var (a, c) = (b.Start(), b.Start());
        b.Group("vault", ["secret.*"]);
        b.Group("notes", ["note.*"]);
        Assert.Equal(Verdict.Denied, b.Join("vault", c, by: c).Verdict);   // judged over the group's kinds, which the kernel adds
        Assert.Equal(Verdict.Admitted, b.Join("notes", c, by: c).Verdict);
        b.Send(a, Broadcast("secret.key@1"));
        Assert.Null(b.Read(c));
    }

    [Fact]
    public void A_watching_group_reads_past_its_cursor_and_takes_nothing_so_a_request_it_reads_is_still_untaken()
    {
        var b = new Bench();
        b.Policy(Rule(Effect.Allow, "*"));
        var (a, c, patroller) = (b.Start(), b.Start(), b.Start());
        b.Group("reviewers", ["work.*"]);
        b.Group("patrol", ["work.*"], watches: true);
        b.Join("reviewers", c);
        b.Join("patrol", patroller);
        var request = b.Send(a, Request(Broadcast("work.review@1"), b.Now.AddMinutes(5))).Seq;
        var seen = b.Read(patroller)!;
        Assert.Equal((request, Verdict.Denied, Verdict.Denied), (seen.Seq, b.Ack(patroller, seen.Receipt, Done()).Verdict, b.Ack(patroller, seen.Receipt).Verdict));
        Assert.Null(b.Read(patroller));   // past its cursor, with nothing to answer, acknowledge or give back
        b.Pass(TimeSpan.FromMinutes(5));   // no take: its take-by time still ran
        Assert.Equal(request, b.Told(a, Kinds.TimedOut).Single().Message.Re);
        Assert.Null(b.Read(c));   // ended untaken: skipped
    }
}
