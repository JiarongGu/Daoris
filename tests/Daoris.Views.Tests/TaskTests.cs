using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using Xunit;

namespace Daoris.Views.Tests;

public sealed class TaskTests
{
    static Message Open(string id, string? parent = null, string? after = null) =>
        new("task.opened@1", id) { Body = JsonSerializer.Serialize(new
        {
            repository = "lib", folder = "/work/lib", branch = "next", title = "Same", brief = "Keep {原文}",
            role = id, parent, after,
        }) };

    static JsonElement Task(Row row) => JsonSerializer.SerializeToElement(row.Task, Messages.Json);

    [Fact]
    public void A_session_links_back_to_its_task_even_after_a_failed_cast_releases_the_claim()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open("a"));
        fold(Open("b", "a"));
        fold(Open("c", "a", "b"));
        fold(new SessionFact.Requested("42", "b", new(), "/work/b", "build", null).ToMessage());
        fold(new("task.claimed@1", "b") { Body = "42" });
        var rows = views.Open(new("home")).Rows;
        Assert.Contains("claim", rows.Single(r => r.Id == "task/a").Acts);
        var sibling = rows.Single(r => r.Id == "task/c");
        Assert.DoesNotContain("claim", sibling.Acts);
        Assert.Equal("task/b", Task(sibling).GetProperty("blockers")[0].GetProperty("target").GetString());
        var held = views.Open(new("session/42")).Rows.Single(r => r.Id == "task/b");
        Assert.Equal("next", Task(held).GetProperty("branch").GetString());
        Assert.Equal("session/42", Task(held).GetProperty("holder").GetString());
        fold(new SessionFact.Closed("42", Failed: "No eligible account").ToMessage());
        fold(new("task.released@1", "b"));
        var released = views.Paint()!.Upsert.Single(r => r.Id == held.Id);
        Assert.Contains("claim", released.Acts);
        var why = Task(released).GetProperty("blockers")[0];
        Assert.Equal("No eligible account", why.GetProperty("text").GetString());
        Assert.Equal("session/42", why.GetProperty("target").GetString());
    }

    [Fact]
    public void The_hold_reason_tracks_the_live_ask_and_limit_without_another_task_transition()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open("a"));
        fold(new SessionFact.Requested("42", "a", new(), "/work", "build", null).ToMessage());
        fold(new("task.claimed@1", "a") { Body = "42" });
        views.Open(new("home"));
        JsonElement Blocker() => Task(views.Paint()!.Upsert.Single(r => r.Id == "task/a")).GetProperty("blockers")[0];
        fold(new(ConfigurationService.Ask, "42") { Re = 91, Body = """
            {"kind":"act.pick@1","subject":"42","session":"42","doors":[],"once":true,"refuse":true,"held":12}
            """ });
        Assert.Equal("ask/4", Blocker().GetProperty("target").GetString());
        fold(new(Kinds.RequestClosed, "42") { Re = 4, Body = "ended" });
        fold(new SessionFact.Became("42", SessionState.WaitingOnPerson).ToMessage());
        Assert.Contains("person", Blocker().ToString());
        fold(new SessionFact.Waiting("42", "day", null, true, 1, default).ToMessage());
        var limit = Blocker();
        Assert.Equal("day", limit.GetProperty("text").GetString());
        Assert.Equal("session/42", limit.GetProperty("target").GetString());
    }

    [Fact]
    public void A_grandchild_steer_changes_the_displayed_subtree_revision_and_the_available_actions()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open("root"));
        fold(Open("a", "root"));
        fold(Open("leaf", "a"));
        var before = views.Open(new("home")).Rows.Single(r => r.Id == "task/a");
        Assert.Contains("pause", before.Acts);
        fold(new("task.noted@1", "leaf") { Body = """{"author":"person","action":"pause","text":""}""" });
        var updates = views.Paint()!.Upsert;
        var parent = updates.Single(r => r.Id == before.Id);
        Assert.True(Task(parent).GetProperty("revision").GetInt64() > Task(before).GetProperty("revision").GetInt64());
        var leaf = updates.Single(r => r.Id == "task/leaf");
        Assert.Contains("resume", leaf.Acts);
        Assert.DoesNotContain("claim", leaf.Acts);
        Assert.Equal("views.task.paused", leaf.State!.Key);
    }
}
