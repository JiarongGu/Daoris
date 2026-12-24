using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;
using static Daoris.Views.Tests.TaskFacts;

namespace Daoris.Views.Tests;

public sealed class TaskTests
{
    [Fact]
    public void The_plan_tracks_a_child_wait_even_when_the_session_has_no_new_facts()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open("root"));
        fold(Open("first", "root"));
        fold(Open("second", "root"));
        fold(new SessionFact.Requested("42", "builder", new(), "/work", "build", null) { Task = "root" }.ToMessage());
        views.Open(new("session/42"));
        PressReply Plan(string? stamp = null) => views.Inspect("session/42", new("", Stamp: stamp, Mode: "plan"))!.Reply!;
        var initial = Plan().Index!;
        fold(new("task.waiting@1", "second") { Body = """["first"]""" });
        var changed = Plan().Index!;
        Assert.Equal("task/first", Assert.Single(changed.Tasks.Single(t => t.Id == "task/second").Blockers).Target);
        Assert.NotEqual(initial.Stamp, changed.Stamp);
        Assert.Equal("inspect.stalePlan", Plan(initial.Stamp).Refusal?.Words.Key);
        var child = views.Paint()!.Upsert.Single(r => r.Id == "task/second");
        Assert.Equal(child.Version, changed.Tasks.Single(t => t.Id == child.Id).Version);
    }

    [Fact]
    public void A_task_shows_the_current_version_of_each_material_and_a_change_replaces_only_the_one_it_names()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(new("task.opened@1", "a") { Body = System.Text.Json.JsonSerializer.Serialize(new
        {
            repository = "lib", folder = "/work", branch = "next", title = "Same", brief = "b", role = "a",
            materials = new[] { new { name = "tide.csv", text = "v1" }, new { name = "note.txt", text = "" } },
        }) });
        views.Open(new("home"));
        fold(new("task.noted@1", "a") { Body = System.Text.Json.JsonSerializer.Serialize(new
            { author = "person", action = "redirect", text = "换表", materials = new[] { new { name = "tide.csv", text = "v2" } } }) });
        var task = views.Paint()!.Upsert.Single(r => r.Id == "task/a").Task!;
        Assert.Equal([("tide.csv", "v2", 2), ("note.txt", "", 1)], task.Materials.Select(m => (m.Name, m.Text, m.Revision)));
        Assert.Equal("b", task.Brief);
    }

    // The brief Work composes is the agent's material: the list, its tooltip and its accessible name show the
    // title the person knows, and the composed words stay readable in the transcript and the evidence.
    [Fact]
    public void A_session_is_titled_by_what_the_person_knows_and_keeps_its_brief_as_evidence()
    {
        var (views, fold) = SnapshotTests.Watch();
        const string composed = "You are the writer.\nTask: Change schema words\nMaterials: ...";
        fold(new SessionFact.Requested("42", "writer", new(), "/work", composed, null) { Task = "a" }.ToMessage());
        fold(new SessionFact.Entered("42", new(1, Entry.Brief, composed)).ToMessage());
        fold(new SessionFact.Requested("7", "reader", new(), "/work", "\n  Read the tide log\nthen the notes", null).ToMessage());
        Row Session(string id) => views.Open(new("home")).Rows.Single(r => r.Id == $"session/{id}");
        Assert.Equal("Read the tide log", Session("7").Text);
        fold(Open());
        var titled = Session("42");
        Assert.Equal(("Same", composed), (titled.Text, titled.Evidence.Request!.Brief));
        Assert.Null(titled.Latest);
        fold(new("window.navigation@1", "session/42") { Body = """{"verb":"rename","text":"Mine","position":0}""" });
        Assert.Equal("Mine", Session("42").Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Waiting_for_a_colleague_needs_no_reply_from_the_person(bool earlyReply)
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open("lead"));
        fold(new SessionFact.Requested("42", "writer", new(), "/work", "notice", null).ToMessage());
        fold(new("task.claimed@1", "lead") { Body = "42" });
        fold(Open("station", "lead"));
        fold(new("task.claimed@1", "station") { Body = "43" });
        if (!earlyReply) fold(new SessionFact.Became("42", SessionState.WaitingOnPerson).ToMessage());
        var home = views.Open(new("home"));
        var waiting = home.Rows.Single(r => r.Id == "session/42");
        if (!earlyReply) Assert.Equal("views.state.WaitingOnTeam", waiting.Detail?.Key);

        fold(new("task.returning@1", "station") { Body = "done" });
        fold(new("task.returned@1", "station"));
        fold(new("task.offered@1", "lead") { Body = "42", Text = "answer" });
        if (earlyReply)
        {
            fold(new SessionFact.Entered("42", new(1, Entry.Message, "change", From: "service:work") { OperationId = "work/99" }, 1).ToMessage());
            fold(new SessionFact.Taken("42", 1).ToMessage());
            fold(new SessionFact.Became("42", SessionState.WaitingOnPerson).ToMessage());
        }
        // Work owes the writer a wake even if the last colleague finished before the writer went idle.
        var transit = views.Open(new("home")).Rows.Single(r => r.Id == waiting.Id);
        Assert.Equal(SessionSection.Active, transit.Section);
        Assert.Equal("views.state.WaitingOnTeam", transit.Detail?.Key);
        var input = earlyReply ? 2 : 1;
        fold(new SessionFact.Entered("42", new(input, Entry.Message, "answer", From: "service:work")
            { OperationId = earlyReply ? "work/8" : "work/9" }).ToMessage());
        fold(new SessionFact.TurnStarted("42", 1, 2, input).ToMessage());
        fold(new SessionFact.Became("42", SessionState.Working).ToMessage());
        fold(new SessionFact.Became("42", SessionState.WaitingOnPerson).ToMessage());
        var next = views.Paint()!.Upsert.Single(r => r.Id == waiting.Id);
        Assert.Equal(SessionSection.NeedsYou, next.Section);
        Assert.True(next.Version > waiting.Version);
    }

    [Fact]
    public void An_answer_in_the_writers_session_is_visible_on_the_task_immediately()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open("a"));
        fold(new SessionFact.Requested("42", "builder", new(), "/work", "build", null).ToMessage());
        fold(new("task.claimed@1", "a") { Body = "42" });
        views.Open(new("home"));
        fold(new SessionFact.Entered("42", new(1, Entry.Message, "two plants", From: "person")).ToMessage());
        var task = views.Paint()!.Upsert.Single(r => r.Id == "task/a").Task!;
        Assert.Equal(1, task.NoteCount);
        Assert.Equal("two plants", Assert.Single(task.Notes).Text);
    }

    [Fact]
    public void A_session_links_back_to_its_task_even_after_a_failed_cast_releases_the_claim()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open("a"));
        fold(Open("b", "a", within: true));
        fold(Open("c", "a", ["b"], within: true));
        fold(new SessionFact.Requested("42", "b", new(), "/work/b", "build", null).ToMessage());
        fold(new("task.claimed@1", "b") { Body = "42" });
        var rows = views.Open(new("home")).Rows;
        Assert.DoesNotContain("claim", rows.Single(r => r.Id == "task/a").Acts);
        var sibling = rows.Single(r => r.Id == "task/c");
        Assert.DoesNotContain("claim", sibling.Acts);
        Assert.Equal("task/b", Assert.Single(sibling.Task!.Blockers).Target);
        var held = views.Open(new("session/42")).Rows.Single(r => r.Id == "task/b");
        Assert.Equal("next", held.Task!.Branch);
        Assert.Equal("session/42", held.Task.Holder);
        fold(new SessionFact.Closed("42", Failed: "No eligible account").ToMessage());
        fold(new("task.released@1", "b"));
        var released = views.Paint()!.Upsert.Single(r => r.Id == held.Id);
        Assert.Contains("claim", released.Acts);
        var why = Assert.Single(released.Task!.Blockers);
        Assert.Equal("No eligible account", why.Text);
        Assert.Equal("session/42", why.Target);
    }

    [Fact]
    public void A_provider_retry_is_a_wait_on_both_the_session_and_its_task()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open("a"));
        void Send(SessionFact fact) => fold(fact.ToMessage());
        Send(new SessionFact.Requested("42", "builder", new(), "/work", "build", null) { Task = "a" });
        fold(new("task.claimed@1", "a") { Body = "42" });
        Send(new SessionFact.Entered("42", new(1, Entry.Message, "begin", From: RuntimeProtocol.Person)));
        Send(new SessionFact.RunOpened("42", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new SessionFact.TurnStarted("42", 1, 1, 1));
        Send(new SessionFact.TurnEnded("42", 1, 1, null, "providerFailed") { Outage = Outage.Passing });
        Send(new SessionFact.Entered("42", new(2, Entry.Continue, "continue")));
        Send(new SessionFact.Became("42", SessionState.Starting));
        var rows = views.Open(new("home")).Rows;
        foreach (var id in new[] { "session/42", "task/a" })
        {
            var row = rows.Single(r => r.Id == id);
            Assert.Equal("views.outage", row.Detail?.Key);
            Assert.Equal(Signal.Rest, row.Signal);
            Assert.Null(row.Limit);
        }
        Send(new SessionFact.TurnStarted("42", 1, 2, 2));
        Send(new SessionFact.Became("42", SessionState.Working));
        Assert.Equal(Signal.Live, views.Paint()!.Upsert.Single(r => r.Id == "task/a").Signal);
    }

    [Fact]
    public void The_hold_reason_tracks_the_live_ask_and_limit_without_another_task_transition()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open("a"));
        fold(new SessionFact.Requested("42", "a", new(), "/work", "build", null).ToMessage());
        fold(new("task.claimed@1", "a") { Body = "42" });
        views.Open(new("home"));
        BoardBlocker Blocker() => views.Paint()!.Upsert.Single(r => r.Id == "task/a").Task!.Blockers[0];
        fold(new(ConfigurationService.Ask, "42") { Re = 91, Body = """
            {"kind":"act.pick@1","subject":"42","session":"42","doors":[],"once":true,"refuse":true,"held":12}
            """ });
        Assert.Equal("ask/4", Blocker().Target);
        fold(new(Kinds.RequestClosed, "42") { Re = 4, Body = "ended" });
        fold(new SessionFact.Became("42", SessionState.WaitingOnPerson).ToMessage());
        Assert.Contains("person", Blocker().Words.Key, StringComparison.OrdinalIgnoreCase);
        fold(new SessionFact.Waiting("42", "day", null, true, 1, default).ToMessage());
        var limit = Blocker();
        Assert.Equal("day", limit.Text);
        Assert.Equal("session/42", limit.Target);
        fold(new SessionFact.RunWaiting("42", 1).ToMessage());
        var update = views.Paint()!.Upsert;
        var exit = Assert.Single(update.Single(r => r.Id == "task/a").Task!.Blockers);
        Assert.Equal(update.Single(r => r.Id == exit.Target).Detail, exit.Words);
        Assert.Null(exit.Next);
        Assert.Null(exit.Text);
    }

    [Theory]
    [InlineData(false, "claim")]
    [InlineData(true, "resume")]
    public void A_released_checkout_waits_for_its_last_helper_before_offering_a_writer(bool paused, string action)
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open("root"));
        fold(Open("a", "root"));
        fold(new SessionFact.Requested("42", "a", new(), "/work", "build", null) { Lease = "copy" }.ToMessage());
        fold(new("task.claimed@1", "a") { Body = "42" });
        var act = new ActId(1, 1, "help");
        fold(new SessionFact.ActIntended("42", act, ActClass.Door, Session.HelperStart, "help", Catch.Decided).ToMessage());
        fold(new SessionFact.Requested("43", "b", new(), "/work", "help", null, new("42", act)).ToMessage());
        if (paused)
            foreach (var id in new[] { "root", "a" })
                fold(new("task.noted@1", id) { Body = """{"author":"person","action":"pause","text":""}""" });
        fold(new SessionFact.Closed("42").ToMessage());
        fold(new("task.released@1", "a"));
        var rows = views.Open(new("home")).Rows;
        var child = rows.Single(r => r.Id == "task/a");
        Assert.DoesNotContain(action, child.Acts);
        Assert.Contains(child.Task!.Blockers, b => b.Words.Key == "tasks.settling");
        Assert.Contains("redirect", child.Acts);
        var parent = rows.Single(r => r.Id == "task/root");
        if (paused) Assert.Equal(1, parent.Task!.Steering.Single(s => s.Action == action).Count);
        fold(new SessionFact.Closed("43").ToMessage());
        var updates = views.Paint()!.Upsert;
        var available = updates.Single(r => r.Id == child.Id);
        Assert.Contains(action, available.Acts);
        Assert.DoesNotContain(available.Task!.Blockers, b => b.Words.Key == "tasks.settling");
        if (paused)
        {
            var fresh = updates.Single(r => r.Id == parent.Id).Task!;
            Assert.Equal(2, fresh.Steering.Single(s => s.Action == action).Count);
            Assert.True(fresh.Revision > parent.Task!.Revision);
        }
    }

    [Fact]
    public void Capacity_updates_follow_the_header_without_advancing_the_steering_revision()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open("a"));
        fold(new SessionFact.Requested("42", "a", new(), "/work", "build", null).ToMessage());
        fold(new("task.claimed@1", "a") { Body = "42" });
        fold(new SessionFact.Became("42", SessionState.Queued).ToMessage());
        var before = views.Open(new("home")).Rows.Single(r => r.Id == "task/a");
        views.Room("42", new("processors", 0.5, 1, "9"));
        var rows = views.Paint()!.Upsert;
        var queued = rows.Single(r => r.Id == before.Id);
        Assert.Equal(rows.Single(r => r.Id == "session/42").Detail, Assert.Single(queued.Task!.Blockers).Words);
        Assert.Equal(before.Task!.Revision, queued.Task.Revision);
        fold(new SessionFact.Became("42", SessionState.Starting).ToMessage());
        Assert.Empty(views.Paint()!.Upsert.Single(r => r.Id == before.Id).Task!.Blockers);
    }

    [Fact]
    public void A_new_peer_updates_the_offered_wait_targets_without_offering_self_or_another_repository()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open("a"));
        fold(Open("other", repository: "elsewhere"));
        var alone = views.Open(new("home")).Rows.Single(r => r.Id == "task/a");
        Assert.DoesNotContain("wait", alone.Acts);
        fold(Open("b"));
        var updated = views.Paint()!.Upsert.Single(r => r.Id == alone.Id);
        Assert.Contains("wait", updated.Acts);
        Assert.Equal(["b"], updated.Task!.Targets);
        fold(new("task.waiting@1", "b") { Body = """["a"]""" });
        Assert.DoesNotContain("wait", views.Paint()!.Upsert.Single(r => r.Id == alone.Id).Acts);
    }

    [Fact]
    public void A_grandchild_steer_changes_the_displayed_subtree_revision_and_the_available_actions()
    {
        var (views, fold) = SnapshotTests.Watch();
        Message[] facts = [
            Open("root"), Open("a", "root"), Open("peer"), Open("leaf", "a"),
            Open("next", "a", ["leaf", "peer"]),
            new("task.noted@1", "leaf") { Body = """{"author":"person","action":"pause","text":""}""" },
            new("task.noted@1", "next") { Body = """{"author":"person","action":"redirect","text":"Later"}""" },
        ];
        foreach (var fact in facts[..^2]) fold(fact);
        var live = views.Open(new("home")).Rows.ToDictionary(r => r.Id);
        var before = live["task/a"];
        Assert.Contains("pause", before.Acts);
        foreach (var fact in facts[^2..]) fold(fact);
        var updates = views.Paint()!.Upsert;
        var parent = updates.Single(r => r.Id == before.Id);
        Assert.True(parent.Task!.Revision > before.Task!.Revision);
        var leaf = updates.Single(r => r.Id == "task/leaf");
        Assert.Contains("resume", leaf.Acts);
        Assert.DoesNotContain("claim", leaf.Acts);
        Assert.Equal("views.task.paused", leaf.State!.Key);
        Assert.Equal(["task/leaf", "task/next"], parent.Children);
        Assert.Equal(["task/leaf", "task/peer"], updates.Single(r => r.Id == "task/next").Task!.Blockers.Select(b => b.Target));
        using var replay = new ViewService((_, _, _) => []);
        long pos = 0;
        foreach (var fact in facts)
            replay.Watch.Row(new(new(++pos, null, default, fact), pos, 0, 0, null, false, default, false));
        replay.Watch.CaughtUp(pos);
        foreach (var row in updates) live[row.Id] = row;
        foreach (var row in replay.Open(new("home")).Rows.Where(r => r.Kind is "task" or "list"))
        {
            var current = live[row.Id];
            Assert.Equal(row.Children, current.Children);
            Assert.Equal(row.Acts, current.Acts);
            Assert.Equivalent(row.Task, current.Task, strict: true);
        }
    }

    [Fact]
    public void A_part_links_back_to_the_request_it_answers_before_work_starts()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open("notice", repository: "", workspace: "club"));
        fold(Open("page", "notice", repository: "site", workspace: "web"));
        fold(Open("copy", "page", repository: "site", workspace: "web", within: true));
        var rows = views.Open(new("home")).Rows;
        var page = rows.Single(r => r.Id == "task/page").Task!;
        Assert.Equal(("web", "site", "task/notice"), (page.Workspace, page.Repository, page.Answers));
        Assert.Equal("task/page", rows.Single(r => r.Id == "task/copy").Task!.Answers);
    }

    // A part's reply goes back to the request that handed it out and is read only there, with the lead's whole result.
    [Fact]
    public void A_part_reply_names_its_place_and_request_and_only_the_lead_result_is_read()
    {
        var (views, fold) = SnapshotTests.Watch();
        void Written(string id, string text)
        {
            fold(new("task.staffing@1", id) { Re = 7 });
            fold(new("task.claimed@1", id) { Body = "42" });
            fold(Checking(7, id: id, text: text));
        }
        fold(Open("lead", repository: ""));
        var available = views.Open(new("home")).Rows.Single(r => r.Id == "task/lead").Acts;
        Assert.Contains("split", available);
        Assert.DoesNotContain("wait", available);
        fold(Open("ash", "lead", repository: "", workspace: "orchard"));
        Written("ash", "20:05 连廊西口 云雀号");
        fold(new("task.returning@1", "ash") { Body = "done" });
        fold(new("task.returned@1", "ash"));
        Written("lead", "两句话的通知");
        var rows = views.Open(new("home")).Rows;
        var part = rows.Single(r => r.Id == "task/ash").Task!;
        Assert.Equal("orchard", part.Workspace);
        Assert.Equal("task/lead", part.Answers);
        Assert.False(part.Result!.Reading);
        // The answer is already with the lead. Changing it here would start a session with no one waiting for it.
        Assert.DoesNotContain(part.Steering, choice => choice.Action == "redirect");
        var lead = rows.Single(r => r.Id == "task/lead").Task!;
        Assert.Equal(1, lead.Steering.Single(choice => choice.Action == "redirect").Count);
        Assert.Null(lead.Answers);
        Assert.True(lead.Result!.Reading);
        fold(new("task.noted@1", "lead") { Body = """{"author":"person","text":"","action":"pause"}""" });
        Assert.False(views.Paint()!.Upsert.Single(r => r.Id == "task/lead").Task!.Result!.Reading);
    }
}
