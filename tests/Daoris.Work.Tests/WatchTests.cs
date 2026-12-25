using System.Text.Json;
using Daoris.Configuration;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

// Where work stands and who hears that it does not move (note 77).
public sealed partial class BoardTests
{
    static readonly Cast Maker = new("first", "requested", Account: "day");
    readonly Dictionary<string, (int Entry, int Turn)> said = [];

    Task Fact(SessionFact fact) => runtime.SendAdmittedAsync(fact.ToMessage());

    // A turn as Runtime records it: its input, its work and its end, after which the session has nothing left to do.
    async Task Turn(string session, string? says = null, bool ends = true, Read? input = null, InterruptSource? by = null)
    {
        var (entry, turn) = said.GetValueOrDefault(session, (2, 0));
        if (turn == 0) await Fact(new SessionFact.RunOpened(session, 1, Maker, null, Opening.Cold, Seeding.Native, [], null, 0));
        if (input is not null) await Receive(input, ++entry);
        else await Fact(new SessionFact.Entered(session, new(++entry, turn == 0 ? Entry.Brief : Entry.Continue, "Go on.")));
        await Fact(new SessionFact.TurnStarted(session, 1, ++turn, entry));
        await Fact(new SessionFact.Became(session, SessionState.Working));
        if (says is not null) await Fact(new SessionFact.Entered(session, new(++entry, Entry.Said, says), turn));
        said[session] = (entry, turn);
        if (!ends) return;
        await Fact(new SessionFact.TurnEnded(session, 1, turn, new(turn, "first", null, "m", null), by is null ? "yielded" : "interrupted") { InterruptedBy = by });
        await Fact(new SessionFact.Became(session, SessionState.WaitingOnPerson));
    }

    // Runtime owed a sign of life since the session's last one and got none.
    Task Silence(string session, bool? busy = false) =>
        Fact(new SessionFact.Silent(session, clock.Now, long.MaxValue) { Programs = 1, Busy = busy });

    async Task<Standing> Stands(string task, Handle? from = null) =>
        (await Ask("status", new { task }, from: from)).GetProperty("standing").Deserialize<Standing>(Wire)!;

    // Time goes by with the service at work in between, so everything it waits for falls due in turn.
    async Task Later(TimeSpan span)
    {
        for (var end = clock.Now + span; clock.Now < end;) await Minute();
    }

    async Task Minute()
    {
        clock.Now += TimeSpan.FromMinutes(1);
        await Ask("board", new { repository = "lib" });
        await Ask("board", new { repository = "lib" });
    }

    // The next word Work sends, whenever that is.
    async Task<Read> Word()
    {
        var word = Take(runtime, Say);
        for (var minute = 0; !word.IsCompleted && minute < 60; minute++) await Minute();
        Assert.True(word.IsCompleted, "No word in an hour.");
        return await word;
    }

    int Told() => store.Broadcasts(0, long.MaxValue).Count(m => m.Kind == "task.offered@1");
    static readonly TimeSpan LongAfter = TimeSpan.FromHours(3);

    [Fact]
    public async Task A_part_that_ends_its_turn_with_nothing_handed_back_is_asked_for_it_then_its_lead_is_told_then_the_person()
    {
        var (_, parts) = await Delegated(1);
        await Turn("lead", "等回复。");
        await Turn("d1", "要不要把雨天也写上？");

        // The writer still has everything it did, so it hears first that nothing reached whoever waits for it.
        var reminder = await Word();
        Assert.Equal("d1", reminder.Message.Message.Subject);
        Assert.Contains("hand_back", reminder.Message.Message.Body);
        await Turn("d1", "还差一个决定：雨天在哪儿集合？", input: reminder);

        // It has nothing more to give. Its lead gets its words and which part they belong to.
        var told = await Word();
        Assert.Equal("lead", told.Message.Message.Subject);
        Assert.Contains(parts[0], told.Message.Message.Body);
        Assert.Contains("雨天在哪儿集合", told.Message.Message.Body);
        Assert.Equal((Stand.Colleague, "session/lead"), ((await Stands(parts[0])).Is, (await Stands(parts[0])).With));
        await Turn("lead", "再等等。", input: told);

        // Told once, the lead let it lie. The person sees it, and nobody is asked a second time.
        await Later(LongAfter);
        Assert.Equal((Stand.Person, null), ((await Stands(parts[0])).Is, (await Stands(parts[0])).With));
        Assert.Equal(2, Told());
    }

    [Fact]
    public async Task Parts_that_fall_silent_together_reach_their_lead_as_one_message_across_a_restart_and_nobody_is_stopped()
    {
        var (task, parts) = await Delegated();
        await Turn("lead", "等回复。");
        await Turn("d1", ends: false);
        await Turn("d2", ends: false);
        await Silence("d1", busy: true);
        await Silence("d2");
        Assert.Equal(Stand.Unresponsive, (await Stands(task)).Root.Is);
        await Restart();
        var told = await Word();
        Assert.Equal("lead", told.Message.Message.Subject);
        Assert.All(parts, part => Assert.Contains(part, told.Message.Message.Body));
        await Turn("lead", "再等等。", input: told);
        await Restart();
        await Later(LongAfter);
        Assert.Equal(1, Told());
        Assert.DoesNotContain(store.Broadcasts(0, long.MaxValue), m => m.Kind == Stop);
        Assert.Equal((Stand.Unresponsive, null), ((await Stands(parts[0])).Is, (await Stands(parts[0])).With));

        // A sign of life ends it. A later standstill is another one, so its lead hears again.
        await Turn("d1", ends: false);
        Assert.Equal(Stand.Progressing, (await Stands(parts[0])).Is);
        clock.Now += TimeSpan.FromMinutes(1);
        await Silence("d1");
        Assert.DoesNotContain(parts[1], (await Word()).Message.Message.Body);
    }

    [Fact]
    public async Task A_lead_that_already_left_is_not_woken_and_the_silent_part_is_the_persons()
    {
        var (_, parts) = await Delegated(1);
        await Yielded();
        await Turn("d1", ends: false);
        await Silence("d1");
        await Later(LongAfter);
        var stands = await Stands(parts[0]);
        Assert.Equal((Stand.Unresponsive, null), (stands.Is, stands.With));
        Assert.Equal(0, Told());
    }

    [Fact]
    public async Task A_turn_the_person_broke_off_is_theirs_and_no_word_sets_it_going_again()
    {
        var (_, parts) = await Delegated(1);
        await Turn("lead", "等回复。");
        await Turn("d1", "先写雨天。", by: InterruptSource.Person);
        await Later(LongAfter);
        Assert.Equal(Stand.Person, (await Stands(parts[0])).Is);
        Assert.Equal(0, Told());
    }

    [Fact]
    public async Task A_lead_and_a_writer_that_get_nowhere_between_them_stop_after_a_few_words()
    {
        var (_, parts) = await Delegated(1);
        await Turn("lead", "等回复。");
        await Turn("d1", "好了。");
        for (var last = 0; ; last = Told())
        {
            await Later(TimeSpan.FromMinutes(5));
            if (Told() == last) break;
            Assert.True(Told() < 10);
            var word = await Take(runtime, Say);
            await Turn(word.Message.Message.Subject, "好了。", input: word);
            // Whatever the lead says, the writer takes another turn and ends it the same way.
            if (word.Message.Message.Subject == "lead") await Turn("d1", "好了。");
        }
        Assert.Equal(Stand.Person, (await Stands(parts[0])).Is);
        Assert.True(Told() > 1);
    }

    [Fact]
    public async Task A_lead_can_read_how_its_part_goes_and_what_holds_it_while_others_still_cannot()
    {
        var task = await Leading();
        await using var lead = await Lead("lead", Events, Rides);
        var parts = await HandedOut(task, lead, 2);
        await Turn("d1", ends: false);
        await Fact(new SessionFact.Waiting("d2", "day", clock.Now.AddHours(2), false, 1, clock.Now.AddHours(2)));
        await Fact(new SessionFact.Became("d2", SessionState.WaitingOnPerson));
        Assert.Equal(Stand.Progressing, (await Stands(parts[0], lead)).Is);
        var limited = await Stands(parts[1], lead);
        Assert.Equal((Stand.Resource, "limit", clock.Now.AddHours(2)), (limited.Is, limited.Reason, limited.Until));
        // One call shows the whole team.
        var team = (await Ask("status", new { task }, from: lead)).GetProperty("standings");
        Assert.Equal(parts.Order(), team.EnumerateObject().Select(p => p.Name).Order());
        await using var d1 = await Plain("d1");
        await Ask("status", new { task = parts[1] }, from: d1, refused: true);
        // Reading it gives no power to report on it.
        await Ask("status", new { task = parts[0], status = "abandoned" }, from: lead, refused: true);
    }

    [Fact]
    public async Task A_lead_that_waits_for_work_nobody_took_up_shows_that_it_is_the_persons_and_is_not_told_again()
    {
        var (task, holder) = await Staffed("parent");
        var other = await Open("Proofread");
        await Ask("wait", new { task, tasks = new[] { other } });
        await Turn(holder, "Waiting.");
        await Later(TimeSpan.FromMinutes(30));
        var stands = await Stands(task);
        Assert.Equal((Stand.Colleague, "task", $"task/{other}"), (stands.Is, stands.Reason, stands.On));
        Assert.Equal((Stand.Person, "unstaffed"), (stands.Root.Is, stands.Root.Reason));
        Assert.Equal(0, Told());
    }

    [Fact]
    public async Task Parts_nobody_can_take_up_reach_the_lead_that_split_them_once_and_not_while_they_are_tried_again()
    {
        var (task, holder) = await Staffed("parent");
        var parts = (await Ask("split", new { task, children = Parts, ordered = true })).EnumerateArray().Select(Id).ToArray();
        await Turn(holder, "Split. Waiting.");
        Assert.Equal("staffing", (await Stands(parts[0])).Reason);
        var second = await Stands(parts[1]);
        Assert.Equal((Stand.Colleague, $"task/{parts[0]}"), (second.Is, second.On));
        Assert.Null(second.With);
        Assert.Equal(0, Told());
        const string why = "The first part has no valid workspace.";
        await RefuseCopy(CopyRefusedException.Setup, why);
        // Work tries once more by itself and says when. Its lead has nothing to do yet.
        var again = await Stands(parts[0]);
        Assert.Equal((Stand.Resource, "retry"), (again.Is, again.Reason));
        Assert.True(again.Until > clock.Now);
        Assert.Equal(0, Told());
        clock.Now = again.Until!.Value;
        await RefuseCopy(CopyRefusedException.Setup, why);
        // Nobody could begin on it. The part that needed it comes back with it, in the same words to the same lead.
        var told = await Word();
        Assert.Equal(holder, told.Message.Message.Subject);
        Assert.Contains(why, told.Message.Message.Body);
        Assert.All(parts, part => Assert.Contains(part, told.Message.Message.Body));
        foreach (var part in parts) Assert.Equal("abandoned", await Status(part));
        await Turn(holder, "I will do it another way.", input: told);
        await Restart();
        await Later(LongAfter);
        Assert.Equal(1, Told());
    }

    [Fact]
    public async Task A_notice_left_unread_does_not_keep_a_finished_result_from_its_reader()
    {
        var (task, _) = await Delegated(1);
        await Turn("lead", "等回复。");
        await Turn("d1", ends: false);
        await Silence("d1");
        Assert.Equal(Value.Of("notice"), (await Word()).Message.Message.Attrs["delivery"]);
        // The part answers after all and the lead, taking the answer, finishes without ever opening the notice.
        await PartBack("d1", "17:45 蓝鲸厅集合。");
        var answer = await Take(runtime, Say);
        await Turn("lead", "写好了。", input: answer);
        await runtime.SendAdmittedAsync(new SessionFact.Closed("lead", Notice).ToMessage());
        await Room("r1", reader: true);
        Assert.Equal("checking", await Status(task));
    }

    [Fact]
    public async Task A_silent_reader_shows_on_the_task_it_reads_and_stays_its_readings_business()
    {
        var task = await Leading("w1");
        await runtime.SendAdmittedAsync(new SessionFact.Closed("w1", Notice).ToMessage());
        var start = await Room("r1", reader: true);
        var m = start.Message.Message;
        await Fact(new SessionFact.Requested("r1", "reader", new(), "/agent-home/copies/r1", m.Body, null)
            { Lease = "r1", ReadOnly = true, Avoid = ["w1"], Task = m.Subject });
        await Answer(runtime, start, new(Started, "r1"));
        await Turn("r1", ends: false);
        await Silence("r1");
        var stands = await Stands(task);
        Assert.Equal((Stand.Colleague, "reader", "session/r1"), (stands.Is, stands.Reason, stands.On));
        Assert.Equal(Stand.Unresponsive, stands.Root.Is);
        await Ask("board", new { repository = "lib" });
        Assert.Equal(0, Told());
    }

    [Fact]
    public async Task A_return_that_keeps_failing_says_why_and_is_tried_ever_more_slowly_until_it_works()
    {
        var (task, holder) = await Staffed("one");
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        await Pass(task);
        var began = clock.Now;
        var tries = 0;
        while (clock.Now - began < TimeSpan.FromMinutes(20))
        {
            Assert.True(++tries < 500, $"{tries} tries in {clock.Now - began}.");
            // The next timer may belong to another service. Follow the retry Work actually scheduled.
            var due = new TaskCompletionSource<DateTimeOffset>(TaskCreationOptions.RunContinuationsAsynchronously);
            store.Writing = changes =>
            {
                foreach (var row in changes.Messages)
                    if (row.Message is { Kind: "work.due@1", Due: { } when } && row.Message.Subject == task) due.TrySetResult(when);
            };
            await Answer(copies, await Take(copies, CopiesService.Return), new("copies.refused@1", "one") { Text = "The folder is in use." });
            var retry = await due.Task.WaitAsync(until);
            store.Writing = null;
            Assert.True(retry > clock.Now);
            // Whoever looks is told the very moment the timer is set for.
            Assert.Equal(retry, (await Stands(task)).Until);
            if (tries == 1)
            {
                await Restart();   // Recovery already sent it, even though the old timer was for later.
                Assert.Null((await Stands(task)).Until);
            }
            clock.Now = retry;
            await Status(task);
        }
        var stands = await Stands(task);
        Assert.Equal((Stand.Resource, "retry", began), (stands.Is, stands.Reason, stands.Since));
        Assert.Null(stands.Until);   // The timer has fired and the return is still in flight.
        await Returned("one");
        await Unheld(task, "done");
    }
}
