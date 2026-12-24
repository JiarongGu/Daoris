using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Runtime;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work.Tests;

// One request with several divisions of labour under way at once (note 78). Work handed on starts by itself and answers to whoever handed it on, wherever
// it is done. What changes, fails, ends early or restarts touches only what it concerns: nothing finished is done again and nothing unfinished is dropped.
public sealed partial class BoardTests
{
    int Sent(string kind) => store.Broadcasts(0, long.MaxValue).Count(m => m.Kind == kind);

    static object Asking(object part, params string[] first) => part switch
    {
        _ when ReferenceEquals(part, Delegations[0]) => new { title = "活动安排", brief = "雨天场几点在哪儿集合、几点散场？", role = "events", workspace = "camp", tasks = first },
        _ => new { title = "接驳安排", brief = "雨天场散场后在哪儿搭哪班接驳车？", role = "rides", workspace = "valley", tasks = first },
    };

    [Fact]
    public async Task A_change_starts_the_lead_at_once_with_what_is_still_out_and_stops_no_part()
    {
        var (task, ids) = await Delegated();
        await Yielded();
        await PartBack("d1", "17:45 蓝鲸厅集合。");
        await Ask("redirect", new { task, text = Change }, seat: "desktop");
        Assert.Equal(("working", "staffing"), (await Status(ids[1]), await Status(task)));
        var again = await Begin(await Take(runtime, Start), "lead2");
        Assert.Contains(Change, again);
        Assert.Contains("17:45 蓝鲸厅集合。\n(It answers what was asked before the latest change.)", again);
        Assert.Contains($"Task {ids[1]} (接驳安排): rides in valley, working.", again);

        // The lead sends the change on to the part it touches, in its own words; the finished one is left alone.
        await using var lead = await Lead("lead2", Events, Rides);
        const string Later = "接驳改看 20:20 以后的班次。";
        await Ask("redirect", new { task = ids[1], text = Later }, from: lead);
        Assert.Equal(Later, await Told("d2"));
        await Yielded("lead2");
        await PartBack("d2", "20:35 连廊西口，云雀号。");
        var last = await Begin(await Take(runtime, Start), "lead3");
        Assert.Contains("20:35 连廊西口", last);
        Assert.Equal((3, 0), (Openings(), Sent(Stop)));
    }

    [Fact]
    public async Task A_part_that_comes_back_without_an_answer_wakes_its_lead_while_the_others_work_on()
    {
        var (task, ids) = await Delegated();
        await Yielded();
        await PartBack("d1", failed: "the driver could not sign in");
        Assert.Equal(("staffing", "working"), (await Status(task), await Status(ids[1])));
        var again = await Begin(await Take(runtime, Start), "lead2");
        Assert.Contains("the driver could not sign in", again);
        Assert.Contains($"Task {ids[1]}", again);
        // An answer is not a reason to start a lead that still waits for another.
        await Yielded("lead2");
        Assert.Equal(("waiting", null), Held(await Ask("status", new { task })));
        await PartBack("d2", "20:05 连廊西口。");
        Assert.Contains("20:05 连廊西口", await Begin(await Take(runtime, Start), "lead3"));
    }

    [Fact]
    public async Task A_part_that_needs_a_colleague_s_answer_starts_by_itself_with_that_answer()
    {
        var task = await Leading();
        await using var lead = await Lead("lead", Events, Rides);
        var ids = (await Ask("split", new { task, children = new[] { Delegations[0], Asking(Delegations[1], "活动安排") } }, from: lead))
            .EnumerateArray().Select(Id).ToArray();
        await Delegate("d1");
        Assert.Equal("waiting", await Status(ids[1]));
        await Yielded();
        await Restart();
        await PartBack("d1", "17:45 蓝鲸厅集合，19:50 散场。");
        var (brief, _) = await Delegate("d2");
        Assert.Contains("19:50 散场", brief);
        // Nobody was started to carry one answer to the next.
        Assert.Equal(("waiting", null), Held(await Ask("status", new { task })));
        await PartBack("d2", "20:05 连廊西口。");
        var again = await Begin(await Take(runtime, Start), "lead2");
        Assert.Contains("19:50 散场", again);
        Assert.Contains("20:05 连廊西口", again);
        Assert.Equal(4, Starts());
    }

    [Fact]
    public async Task A_part_whose_colleague_fails_comes_back_unstarted_and_the_lead_hears_of_both_at_once()
    {
        var task = await Leading();
        await using var lead = await Lead("lead", Events, Rides);
        var ids = (await Ask("split", new { task, children = new[] { Delegations[0], Asking(Delegations[1], "活动安排") } }, from: lead))
            .EnumerateArray().Select(Id).ToArray();
        await Delegate("d1");
        await Yielded();
        await PartBack("d1", failed: "the driver could not sign in");
        var again = await Begin(await Take(runtime, Start), "lead2");
        Assert.Contains("the driver could not sign in", again);
        Assert.Contains($"Task {ids[1]}", again);
        Assert.Equal(("abandoned", 3), (await Status(ids[1]), Starts()));
        // Both go on as the same assignments, in the order they already had.
        await using var next = await Lead("lead2", Events, Rides);
        await Ask("redirect", new { task = ids[0], text = "再试一次。" }, from: next);
        await Ask("redirect", new { task = ids[1], text = "等活动组答复后再查。" }, from: next);
        await Yielded("lead2");
        await Begin(await Room("d1b"), "d1b", room: "d1b");
        Assert.Equal("waiting", await Status(ids[1]));
        await PartBack("d1b", "17:45 蓝鲸厅集合，19:50 散场。");
        Assert.Contains("19:50 散场", (await Delegate("d2")).Brief);
        Assert.Equal(3, Openings());
    }

    [Fact]
    public async Task What_a_lead_says_as_it_yields_reaches_the_next_lead_and_never_the_reader()
    {
        const string Plan = "前两句已定稿：欢迎来读书会，请带一本书。只差接驳时刻。";
        var (_, _) = await Delegated(1);
        await Yielded(said: Plan);
        await Restart();
        await PartBack("d1", "17:45 蓝鲸厅集合。");
        Assert.Contains(Plan, await Begin(await Take(runtime, Start), "lead2"));
        Assert.DoesNotContain(Plan, await Drafted("lead2", Notice, "r1"));
    }

    [Fact]
    public async Task A_returned_part_is_sent_on_as_the_same_assignment_with_its_earlier_answer()
    {
        const string More = "还要写明几点散场。";
        var (task, ids) = await Delegated(1);
        await Yielded();
        await PartBack("d1", "17:45 蓝鲸厅集合。");
        await Begin(await Take(runtime, Start), "lead2");
        await using var lead = await Lead("lead2", Events);
        await Ask("redirect", new { task = ids[0], text = More }, from: lead);
        var brief = await Begin(await Room("d1b"), "d1b", room: "d1b");
        foreach (var kept in (string[])["雨天场几点在哪儿集合", More, "17:45 蓝鲸厅集合"]) Assert.Contains(kept, brief);
        await Yielded("lead2");
        Assert.Equal(("waiting", null), Held(await Ask("status", new { task })));
        await PartBack("d1b", "蓝鲸厅 17:45 集合，19:50 散场。");
        var last = await Begin(await Take(runtime, Start), "lead3");
        Assert.Contains("19:50 散场", last);
        // The corrected answer stands in place of the first.
        Assert.DoesNotContain("17:45 蓝鲸厅集合。", last);
        Assert.Equal(2, Openings());
    }

    [Fact]
    public async Task A_lead_reads_the_state_of_what_it_handed_out_and_a_part_reads_only_its_own()
    {
        var (task, ids) = await Delegated();
        await using var lead = await Lead("lead", Events, Rides);
        Assert.Equal("d2", (await Ask("status", new { task = ids[1] }, from: lead)).GetProperty("holder").GetString());
        await using var part = await Plain("d1");
        await Ask("status", new { task = ids[1] }, from: part, refused: true);
        await Ask("status", new { task }, from: part, refused: true);
    }

    [Fact]
    public async Task A_lead_lost_at_a_restart_goes_on_with_its_own_share_while_its_parts_still_work()
    {
        var (task, ids) = await Delegated();
        await runtime.SendAdmittedAsync(new SessionFact.Closed("lead", null, Failed: LeaseEnded).ToMessage());
        Assert.Equal("staffing", await Status(task));
        var again = await Begin(await Take(runtime, Start), "lead2");
        foreach (var id in ids) Assert.Contains($"Task {id}", again);
        await Yielded("lead2");
        await PartBack("d1", "17:45 蓝鲸厅集合。");
        await PartBack("d2", "20:05 连廊西口。");
        Assert.Contains("20:05 连廊西口", await Begin(await Take(runtime, Start), "lead3"));
        Assert.Equal(3, Openings());
    }

    [Fact]
    public async Task Parts_on_a_project_lead_s_own_line_start_by_themselves_and_the_whole_is_checked_once()
    {
        var (task, holder) = await Staffed("root");
        var line = $"daoris/{branches.Single()}";
        await using var lead = await Agent(holder);
        var ids = (await Ask("split", new { children = Parts }, from: lead)).EnumerateArray().Select(Id).ToArray();
        Assert.Equal(("staffing", "staffing"), (await Status(ids[0]), await Status(ids[1])));
        await HandOff(await Take(copies, CopiesService.Take), "a", line);
        await HandOff(await Take(copies, CopiesService.Take), "b", line);
        foreach (var (role, lease) in new[] { ("counter", "a"), ("maker", "b") })
        {
            var start = await Take(runtime, Start);
            Assert.Equal((role, lease), ((start.Message.Message.Attrs["role"] as Value.Text)?.V, (start.Message.Message.Attrs["lease"] as Value.Text)?.V));
            await runtime.SendAdmittedAsync(new SessionFact.Requested(lease, role, new(null, "lib"), $"/agent-home/copies/{lease}", start.Message.Message.Body, null)
                { Lease = lease }.ToMessage());
            await Answer(runtime, start, new(Started, lease) { Attrs = Attrs.None.With("session", lease) });
        }
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder, "两份分头做，回来由我合。").ToMessage());
        foreach (var (session, said) in new[] { ("a", "计数已改。"), ("b", "求和已改。") })
        {
            await runtime.SendAdmittedAsync(new SessionFact.Closed(session, said).ToMessage());
            await Returned(session);
        }
        var again = (await StartIn("root", Brief, later: true)).Message.Message.Body;
        foreach (var said in (string[])["计数已改。", "求和已改。", .. branches.Skip(1).Select(b => $"daoris/{b}")]) Assert.Contains(said, again);
        Assert.Equal(0, Sent(Daoris.Delivery.DeliveryService.Prove));
    }

    [Fact]
    public async Task A_change_that_a_landing_overtook_goes_on_by_itself_from_what_landed()
    {
        const string Later = "only the second paragraph";
        var (task, holder) = await Staffed("used");
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        var proof = await Accept(task);
        await Ask("redirect", new { task, text = Later }, seat: "desktop");
        await delivery.SendAdmittedAsync(new("delivery.landing@1", task) { Re = proof.Re,
            Body = """{"state":"landed","line":"line","commit":"abc","head":"witness","tree":"checked","paths":[]}""" });
        await delivery.SendAdmittedAsync(new("delivery.finished@1", task) { Re = proof.Re, Body = "landed" });
        await Returned("used");
        Assert.Equal("staffing", await Status(task));
        await HandOff(await Take(copies, CopiesService.Take), "next");
        await StartIn("next", Brief + Of(Later), later: true);
    }

    [Fact]
    public async Task A_finished_project_task_takes_the_person_s_change_as_the_same_task()
    {
        const string Later = "also the third table";
        var (task, holder) = await Staffed("used");
        await runtime.SendAdmittedAsync(new SessionFact.Closed(holder).ToMessage());
        await Pass(task);
        await Returned("used");
        Assert.Equal("done", await Status(task));
        await Ask("redirect", new { task, text = Later }, seat: "desktop");
        await HandOff(await Take(copies, CopiesService.Take), "next");
        await StartIn("next", Brief + Of(Later), later: true);
        Assert.Equal(1, Openings());
    }
}
