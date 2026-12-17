using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Views.Tests;

public sealed class DeliveryTests
{
    static Message Open(string id = "a", object? retrospective = null) => new("task.opened@1", id)
    {
        Body = JsonSerializer.Serialize(new { repository = "lib", folder = "/work", branch = "next",
            title = "Words", brief = "Change schema words", role = "builder", retrospective }),
    };

    static Message Checking(long claim) => new("task.checking@1", "a") { Re = claim, Body = "builder",
        Attrs = Attrs.None.With("affected", Value.List(["lib"])).With("coverage", "not analysed") };
    static readonly object Run = new { name = "tests", run = "verify", minutes = 5 };
    static Message Pin(string tree, long claim = 7, bool merged = false) => new("delivery.candidate@1", "a")
    {
        Re = claim, Body = JsonSerializer.Serialize(new { commit = "c-" + tree, tree, head = "h-" + tree,
            checks = new[] { Run }, merged, replay = Array.Empty<object>() }),
    };
    static Message Result(string tree, string state) => new("delivery.check@1", "a") { Re = 7,
        Body = JsonSerializer.Serialize(new { commit = "c-" + tree, tree, check = Run, state, output = "raw {文}" }) };

    static (ViewService, Action<Message>) Submitted()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open());
        fold(new("task.staffing@1", "a") { Re = 7 });
        fold(Checking(7));
        fold(Pin("one"));
        return (views, fold);
    }

    static JsonElement Task(Row row) => JsonSerializer.SerializeToElement(row.Task, Messages.Json);

    [Fact]
    public void A_merged_pin_supersedes_the_pass_even_when_the_old_result_arrives_again()
    {
        var (views, fold) = Submitted();
        fold(Result("one", "passed"));
        var first = views.Open(new("home")).Rows.Single(r => r.Kind == "task");
        Assert.False(Task(first).TryGetProperty("history", out _));
        var check = Task(first).GetProperty("requirements")[0];
        Assert.Equal("one", check.GetProperty("tree").GetString());
        Assert.Equal("verify", check.GetProperty("run").GetString());
        fold(Pin("two", merged: true));
        fold(new("delivery.landing@1", "a") { Re = 7, Body = """
            {"state":"waiting","wait":"mergedChecks","line":"next","commit":"c-two","tree":"two","head":"h-two","paths":[]}
            """ });
        fold(Result("one", "passed"));
        var next = views.Paint()!.Upsert.Single(r => r.Kind == "task");
        Assert.Equal(0, next.Task!.Passed);
        Assert.Equal("views.land.mergedChecks", Assert.Single(next.Task.Landings!).State.Key);
        var pin = Task(next).GetProperty("pin");
        Assert.True(pin.GetProperty("merged").GetBoolean());
        Assert.Equal("h-two", pin.GetProperty("head").GetString());
        Assert.Equal("one", Task(next).GetProperty("previous").GetProperty("tree").GetString());
        fold(new("delivery.landing@1", "a") { Re = 7, Body = """
            {"state":"person","line":"next","commit":"c-two","tree":"two","head":"h-two","paths":["daoris.lock"]}
            """ });
        fold(new("delivery.finished@1", "a") { Re = 7, Body = "person" });
        fold(new("task.status@1", "a") { Body = "person" });
        var referral = views.Paint()!.Upsert.Single(r => r.Kind == "task");
        Assert.DoesNotContain("land", referral.Acts);
        Assert.Equal("daoris.lock", Assert.Single(Assert.Single(referral.Task!.Landings!).Paths));
    }

    [Fact]
    public void A_replay_without_a_merge_shows_the_original_evidence_and_why_it_counts_for_the_new_pin()
    {
        var (views, fold) = Submitted();
        fold(Pin("two"));
        var current = views.Open(new("home")).Rows.Single(r => r.Kind == "task").Task!;
        Assert.False(current.Pin!.Merged);
        fold(new("delivery.check@1", "a") { Re = 7, Body = JsonSerializer.Serialize(new
        {
            commit = "c-one", tree = "one", check = Run, state = "passed",
            carriedTo = new { commit = "c-two", tree = "two", reason = "sameProgram" },
        }) });
        var row = views.Paint()!.Upsert.Single(r => r.Kind == "task");
        Assert.Equal(1, row.Task!.Passed);
        var check = Task(row).GetProperty("requirements")[0];
        Assert.Equal("c-one", check.GetProperty("commit").GetString());
        Assert.Equal("one", check.GetProperty("carried").GetProperty("args").GetProperty("tree").GetString());
        Assert.Equal("views.carry.sameProgram", check.GetProperty("carried").GetProperty("key").GetString());
    }

    [Fact]
    public void A_moved_tip_retires_the_pass_and_the_checked_pin()
    {
        var (views, fold) = Submitted();
        fold(Result("one", "passed"));
        fold(new("delivery.finished@1", "a") { Re = 7, Body = "stale" });
        var task = views.Open(new("home")).Rows.Single(r => r.Kind == "task").Task!;
        Assert.Equal("views.record.stale", task.Outcome!.Key);
        Assert.Equal("one", task.Previous!.Tree);
        Assert.Null(task.Pin);
        Assert.Equal(0, task.Passed);
    }

    [Fact]
    public void Returning_an_abandoned_checkout_retires_readiness_and_its_instructions()
    {
        var (views, fold) = Submitted();
        fold(new("delivery.finished@1", "a") { Re = 7, Body = "readyToLand" });
        fold(new("task.status@1", "a") { Body = "readyToLand" });
        fold(new("task.returning@1", "a") { Body = "abandoned" });
        fold(new("task.returned@1", "a"));
        var task = views.Open(new("home")).Rows.Single(r => r.Kind == "task").Task!;
        Assert.Null(task.Outcome);
        Assert.Null(task.Hold);
    }

    [Fact]
    public void Stale_coverage_translates_only_the_label_around_the_diagnostic()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open());
        fold(Checking(7) with { Attrs = Checking(7).Attrs.With("coverage", "stale (bad (input))") });
        var task = views.Open(new("home")).Rows.Single(r => r.Kind == "task").Task!;
        Assert.Equal("bad (input)", task.Coverage.Args!["reason"]);
    }

    [Fact]
    public void Reclaiming_a_held_candidate_retires_its_pass_and_its_ready_outcome()
    {
        var (views, fold) = Submitted();
        fold(Result("one", "passed"));
        fold(new("delivery.finished@1", "a") { Re = 7, Body = "readyToLand" });
        fold(new("task.status@1", "a") { Body = "readyToLand" });
        var ready = views.Open(new("home")).Rows.Single(r => r.Kind == "task");
        Assert.Equal("views.land.missing", Task(ready).GetProperty("hold").GetProperty("key").GetString());
        fold(new("task.staffing@1", "a") { Re = 17 });
        var writing = views.Paint()!.Upsert.Single(r => r.Kind == "task");
        Assert.Null(writing.Task!.Outcome);
        Assert.Equal(0, writing.Task.Passed);
        Assert.Equal(ready.Task!.Pin, writing.Task.Previous);
    }

    [Fact]
    public void The_fix_names_the_failed_check_its_writer_and_the_resubmitted_tree()
    {
        var (views, fold) = Submitted();
        fold(Result("one", "failed"));
        fold(new("delivery.finished@1", "a") { Re = 7, Body = "fix", Text = "diagnosis",
            Attrs = Attrs.None.With("checks", JsonSerializer.Serialize(new[] { Run })) });
        Assert.NotNull(views.Open(new("home")).Rows.Single(r => r.Kind == "task").Task!.Fix);
        fold(new("task.staffing@1", "a") { Re = 11, Text = "fix" });
        fold(new("task.claimed@1", "a") { Body = "repair" });
        var writer = views.Open(new("home")).Rows.Single(r => r.Kind == "task");
        Assert.Null(writer.Task!.Requirements);
        fold(Checking(11));
        fold(Pin("two", 11));
        fold(new("delivery.finished@1", "a") { Re = 11, Body = "readyToLand" });
        fold(new("task.status@1", "a") { Body = "readyToLand" });
        var ready = views.Paint()!.Upsert.Single(r => r.Kind == "task");
        Assert.Contains("land", ready.Acts);
        var fix = Task(ready).GetProperty("fix");
        Assert.Equal("repair", fix.GetProperty("session").GetString());
        Assert.Equal("tests", fix.GetProperty("checks")[0].GetProperty("name").GetString());
        Assert.Equal("one", fix.GetProperty("before").GetProperty("tree").GetString());
        Assert.Equal("two", fix.GetProperty("submitted").GetProperty("tree").GetString());
    }

    [Fact]
    public void A_proposal_updates_the_retrospective_link_even_after_the_copy_returns()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open());
        fold(new("task.status@1", "a") { Body = "abandoned" });
        fold(Open("b", new { repository = "lib", task = "a" }));
        var rows = views.Open(new("home")).Rows;
        var source = rows.Single(r => r.Id == "task/a");
        Assert.Contains("retrospective", source.Acts);
        Assert.Equal("task/b", Task(source).GetProperty("retrospectives")[0].GetString());
        fold(Open("b.proposal"));
        var review = views.Paint()!.Upsert.Single(r => r.Id == "task/b");
        Assert.Equal("task/b.proposal", Task(review).GetProperty("proposal").GetString());
    }

    [Fact]
    public void A_task_shows_only_the_edges_selected_by_Map_and_their_correction_evidence()
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(new(ConfigurationService.Loaded, "settings") { Body = """
            {"repositories":[{"name":"app","folder":"/work/app","line":"main"},{"name":"lib","folder":"/work","line":"next"}]}
            """ });
        fold(Open());
        views.Open(new("home"));
        foreach (var key in new[] { "word", "words" })
            fold(new("map.corrected@1", "app") { Body = JsonSerializer.Serialize(new { act = "add",
                edge = new { consumer = "app", provider = "lib", surface = new { kind = "schema", key } }, reason = key, by = "person" }) });
        var impact = Task(views.Paint()!.Upsert.Single(r => r.Kind == "task")).GetProperty("impact");
        Assert.Equal("app", impact.GetProperty("affected")[1].GetString());
        var edge = Assert.Single(impact.GetProperty("edges").EnumerateArray());
        Assert.Equal("words", edge.GetProperty("history")[0].GetProperty("reason").GetString());
    }
}
