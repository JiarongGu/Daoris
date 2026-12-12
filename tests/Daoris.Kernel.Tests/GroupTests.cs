using static Daoris.Kernel.Tests.Bench;
using Xunit;

namespace Daoris.Kernel.Tests;

/// <summary>Groups (D26, note 40): a broadcast is read by each group that reads its kind, one member of a taking group taking it, under the group's limit
/// and lease; a watching group reads past its cursor and takes nothing.</summary>
public sealed class GroupTests
{
    static Message Request(Message m, DateTimeOffset deadline) => m with { Request = true, Deadline = deadline };

    [Fact]
    public void One_message_read_by_two_groups_of_three_members_each_is_taken_exactly_twice_once_in_each()
    {
        var b = new Bench();
        b.Policy(Rule(Effect.Allow, "*"));
        var members = Enumerable.Range(0, 6).Select(_ => b.Start()).ToList();
        b.Group("reviewers", ["work.*"]);
        b.Group("auditors", ["work.review@1"]);
        foreach (var (member, i) in members.Select((m, i) => (m, i))) Assert.Equal(Verdict.Delivered, b.Join(i < 3 ? "reviewers" : "auditors", member).Verdict);
        var work = b.Send(b.Tester, Broadcast("work.review@1")).Seq;
        var takes = members.Select(b.Read).ToList();
        Assert.Equal([work, work], takes.OfType<Take>().Select(t => t.Seq));
        Assert.Equal((1, 1), (takes[..3].Count(t => t is not null), takes[3..].Count(t => t is not null)));   // one member of each group
        foreach (var take in takes.OfType<Take>()) Assert.Equal(Verdict.Delivered, b.Ack(take.Taker, take.Receipt).Verdict);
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
        Assert.Equal(Verdict.Delivered, b.Send(b.Tester, Verb(Kinds.GroupLeave, new { group = "reviewers", consumer = first })).Verdict);
        var request = b.Send(a, Request(Broadcast("work.review@1", "task-2"), b.Now.AddMinutes(5))).Seq;
        Assert.Null(b.Read(first));   // left: it takes nothing new
        Assert.Equal(Verdict.Delivered, b.Ack(first, held).Verdict);   // what it held stays its to acknowledge
        b.Join("reviewers", next);
        Assert.Equal(Verdict.Delivered, b.Reply(next, request).Verdict);
        Assert.Equal("finished", b.Outcome(request));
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
    public void A_request_two_taking_groups_read_is_untaken_only_once_no_take_holds_it()
    {
        var b = new Bench();
        b.Policy(Rule(Effect.Allow, "*"));
        var (a, c, d) = (b.Start(), b.Start(), b.Start());
        b.Group("reviewers", ["work.*"]);
        b.Group("auditors", ["work.*"]);
        b.Join("reviewers", c);
        b.Join("auditors", d);
        var request = b.Send(a, Request(Broadcast("work.review@1"), b.Now.AddMinutes(5))).Seq;
        var (first, second) = (b.Take(c, request), b.Take(d, request));
        string Said() => string.Join(", ", b.All.Decisions.Where(x => x.Seq == request).Select(x => x.Outcome));
        b.Step(new Command.GiveBack(c, first, b.Now));
        b.Pass(TimeSpan.FromMinutes(5));
        Assert.Equal("allowed, started", Said());   // the other taker holds it: still taken, so its deadline no longer ends it
        b.Step(new Command.GiveBack(d, second, b.Now));
        b.Pass(TimeSpan.Zero);
        Assert.Equal(("allowed, started, given_back", (long?)request), (Said(), b.Told(a, Kinds.TimedOut).Single().Message.Re));   // no take holds it: untaken
    }

    [Fact]
    public void A_task_a_dead_session_had_taken_is_interrupted_and_announced_and_its_group_never_reads_it_again_while_another_reads_its_own()
    {
        var b = new Bench();
        b.Policy(Rule(Effect.Allow, "*"));
        var (session, other, auditor, policy) = (b.Start(), b.Start(), b.Start(), b.Start());
        b.Group("reviewers", ["work.*"]);
        b.Group("auditors", ["work.*"]);
        b.Group("requeue", [Kinds.Interrupted]);
        b.Join("reviewers", session);
        b.Join("reviewers", other);
        b.Join("auditors", auditor);
        b.Join("requeue", policy);
        var task = b.Send(b.Tester, Broadcast("work.review@1")).Seq;
        b.Take(session, task);
        b.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = session }));
        var decided = b.All.Decisions.Last(d => d.Seq == task);
        Assert.Equal("interrupted", decided.Outcome);
        Assert.Contains("reviewers", decided.Error!);   // its group's interruption, named
        Assert.Null(b.Read(other));   // its group never takes it again
        Assert.Equal(task, b.Read(auditor)!.Seq);   // another group reads its own
        var read = b.Read(policy)!;
        var told = b.All.Messages.Single(m => m.Seq == read.Seq).Message;
        Assert.Equal(((long?)null, (long?)task, "reviewers"), (told.About, told.Re, (told.Attrs["group"] as Value.Text)?.V));   // for whoever puts it on the bus again
    }

    [Fact]
    public void Every_group_whose_take_of_a_request_went_with_its_taker_is_announced_and_no_taker_is_told_it_ended()
    {
        foreach (var way in new[] { "end", "detach", "open", "lapse", "family" })
        {
            var b = new Bench();
            b.Policy(Rule(Effect.Allow, "*"));
            var (a, c) = (b.Start(), b.Start());
            var other = way == "family" ? b.Start(from: c) : c;   // the second take its helper's, which ends with it
            b.Group("reviewers", ["work.*"]);
            b.Group("auditors", ["work.*"]);
            b.Join("reviewers", c);
            b.Join("auditors", other);
            var request = b.Send(a, Request(Broadcast("work.review@1"), b.Now.AddMinutes(5))).Seq;
            long[] takes = [b.Read(c)!.Receipt, b.Read(other)!.Receipt];   // one in each group
            b.Now += way == "lapse" ? FakeClock.Lease : TimeSpan.Zero;
            var went = way switch
            {
                "end" or "family" => b.Step(new Command.Send(b.Tester, Verb(Kinds.ConsumerEnd, new { consumer = c }))).Changes,
                "detach" => b.Step(new Command.Cut(c, [.. takes], [])).Changes,
                "lapse" => b.Step(new Command.Tick()).Changes,   // both leases lapse in one tick
                _ => b.Reopen(),   // the kernel stopped and opened again
            };
            var told = went.Messages.Select(m => m.Message).Where(m => m.Re == request).ToList();
            Assert.Equal(["auditors", "reviewers"], told.Where(m => m.Kind == Kinds.Interrupted && m.About is null).Select(m => (m.Attrs["group"] as Value.Text)?.V).Order());
            Assert.DoesNotContain(told, m => m.Kind == Kinds.Ended);   // both takes went with their taker: neither is told the other's end
        }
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
        var ended = b.All.Answers.Single(a => a.Seq == call);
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
        Assert.Equal((Verdict.Delivered, "allowed"), (caught.Verdict, b.Outcome(caught.Seq)));   // its verdict its permit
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
        Assert.Equal(Verdict.Delivered, b.Join("notes", c, by: c).Verdict);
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
