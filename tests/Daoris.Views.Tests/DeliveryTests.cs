using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Xunit;
using static Daoris.Views.Tests.TaskFacts;

namespace Daoris.Views.Tests;

public sealed class DeliveryTests
{
    [Fact]
    public void A_merged_pin_supersedes_the_pass_even_when_the_old_result_arrives_again()
    {
        var (views, fold) = Submitted();
        fold(Result("one", "passed"));
        var first = views.Open(new("home")).Rows.Single(r => r.Kind == "task").Task!;
        var check = Assert.Single(first.Requirements!);
        Assert.Equal(("one", "verify"), (check.Tree, check.Run));
        fold(Pin("two", merged: true));
        fold(new("delivery.landing@1", "a") { Re = 7, Body = """
            {"state":"waiting","wait":"mergedChecks","line":"next","commit":"c-two","tree":"two","head":"h-two","paths":[]}
            """ });
        fold(Result("one", "passed"));
        var next = views.Paint()!.Upsert.Single(r => r.Kind == "task");
        Assert.Equal(0, next.Task!.Passed);
        Assert.Equal("views.land.mergedChecks", Assert.Single(next.Task.Landings!).State.Key);
        Assert.True(next.Task.Pin!.Merged);
        Assert.Equal("h-two", next.Task.Pin.Head);
        Assert.Equal(first.Pin, next.Task.Previous);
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
        var check = Assert.Single(row.Task.Requirements!);
        Assert.Equal("c-one", check.Commit);
        Assert.Equal("one", check.Carried!.Args!["tree"]);
        Assert.Equal("views.carry.sameProgram", check.Carried.Key);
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

    [Theory]
    [InlineData(null)]
    [InlineData("tip")]
    public void A_failed_refresh_has_the_same_label_and_diagnostic_on_the_map_draft_and_both_task_readings(string? commit)
    {
        var (views, fold) = SnapshotTests.Watch();
        var repository = new Repository("lib", "/work", "next", null);
        const string failure = "bad (input) {原文}";
        fold(new(ConfigurationService.Loaded, "settings") { Body = JsonSerializer.Serialize(new { repositories = new[] { repository } }, Messages.Json) });
        var scan = new { repository, coverage = new { repo = "lib", commit, failure, unreadable = Array.Empty<object>(), notes = Array.Empty<object>() },
            declaration = new { kinds = Array.Empty<string>() }, files = Array.Empty<object>() };
        fold(new("map.scanned@1", "map") { Body = JsonSerializer.Serialize(new[] { scan }, Messages.Json) });
        fold(Open());
        fold(Checking(7, new(commit is not null, failure)));
        var rows = views.Open(new("home")).Rows;
        var task = rows.Single(r => r.Kind == "task").Task!;
        var draft = views.Preview("lib", null, task.Brief)!;
        Assert.Equal("map.failed", draft.Coverage.Key);
        Assert.Equal(draft.Coverage, rows.Single(r => r.Id == "map/lib").State);
        Assert.Equal((draft.Coverage, failure), (task.Coverage, task.CoverageFailure));
        Assert.Equal((draft.Coverage, failure), (task.Impact!.Status, task.Impact.Coverage.Failure));
    }

    // The incident: a project that declares no checks and no landing was told its change was ready to land. Nothing had checked it and nothing could land it.
    [Theory]
    [InlineData(true, true, "readyToLand", "readyToLand")]
    [InlineData(true, false, "readyToMerge", "readyToLand")]
    [InlineData(false, true, "uncheckedToLand", "unchecked")]
    [InlineData(false, false, "uncheckedToMerge", "unchecked")]
    public void A_change_that_waits_to_land_says_whether_it_was_checked_and_who_can_land_it(bool isChecked, bool land, string stands, string told)
    {
        var (views, fold) = SnapshotTests.Watch();
        fold(Open());
        fold(new("task.staffing@1", "a") { Re = 7 });
        fold(new("task.claimed@1", "a") { Body = "42" });
        fold(Checking(7));
        fold(new("delivery.candidate@1", "a") { Re = 7, Body = JsonSerializer.Serialize(new
            { commit = "c-one", tree = "one", head = "h-one", checks = isChecked ? new[] { Run } : [], tries = 3, land = land ? "git:local" : null, disabled = true }) });
        if (isChecked) fold(Result("one", "passed"));
        fold(new("delivery.finished@1", "a") { Re = 7, Body = "readyToLand" });
        fold(new("task.status@1", "a") { Body = "readyToLand" });
        var row = views.Open(new("home")).Rows.Single(r => r.Kind == "task");
        Assert.Equal($"views.now.{stands}", row.Detail!.Key);
        Assert.Equal($"views.record.{told}", row.Task!.Outcome!.Key);
        Assert.Equal(land ? "views.land.disabled" : "views.land.missing", row.Task.Hold!.Key);
    }

    [Fact]
    public void Reclaiming_a_held_candidate_retires_its_pass_and_its_ready_outcome()
    {
        var (views, fold) = Submitted();
        fold(Result("one", "passed"));
        fold(new("delivery.finished@1", "a") { Re = 7, Body = "readyToLand" });
        fold(new("task.status@1", "a") { Body = "readyToLand" });
        var ready = views.Open(new("home")).Rows.Single(r => r.Kind == "task");
        Assert.Equal("views.land.missing", ready.Task!.Hold!.Key);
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
        var fix = ready.Task!.Fix!;
        Assert.Equal("repair", fix.Session);
        Assert.Equal("tests", Assert.Single(fix.Checks).Name);
        Assert.Equal("one", fix.Before.Tree);
        Assert.Equal("two", fix.Submitted!.Tree);
    }

    [Fact]
    public void Returning_an_abandoned_checkout_retires_readiness_and_preserves_retrospective_links()
    {
        var (views, fold) = Submitted();
        fold(new("delivery.finished@1", "a") { Re = 7, Body = "readyToLand" });
        fold(new("task.status@1", "a") { Body = "readyToLand" });
        fold(new("task.returning@1", "a") { Body = "abandoned" });
        fold(new("task.returned@1", "a"));
        fold(Open("b", retrospective: new { repository = "lib", task = "a" }));
        var rows = views.Open(new("home")).Rows;
        var source = rows.Single(r => r.Id == "task/a");
        Assert.Null(source.Task!.Outcome);
        Assert.Null(source.Task.Hold);
        Assert.Contains("retrospective", source.Acts);
        Assert.Equal("task/b", Assert.Single(source.Task!.Retrospectives));
        fold(Open("b.proposal"));
        var review = views.Paint()!.Upsert.Single(r => r.Id == "task/b");
        Assert.Equal("task/b.proposal", review.Task!.Proposal);
    }
}
