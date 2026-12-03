using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Delivery.Tests;

/// <summary>What a run tells the session rail: its requirements about its quest, what works for it (an open gate's process, the reader) as actors, and the output of a gate.</summary>
public class RailRowsTests
{
    [Fact]
    public void A_run_names_its_quest_on_each_requirement_and_what_works_for_it_as_actors_an_open_gate_a_process_with_a_stop_and_the_reader_the_agent_that_read()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var candidate = new Candidate("abc", "tree", "change");
        var taken = new Taken("r", "quest", "work", "main", "c1", "p");
        var requests = new Requests();
        var gate = RunState.Of([(t, taken), (t.AddMinutes(1), new Submitted(candidate)), (t.AddMinutes(2), requests.Ask("checks", "abc", key: "tree"))], requests.Of);
        var read = RunState.Of([(t, taken), (t.AddMinutes(1), new Submitted(candidate)),
            (t.AddMinutes(2), requests.End(requests.Ask("reader", "abc", key: "change", answerer: "role:reader"), Outcome.Pass, t.AddMinutes(3), tier: "stub-large", by: "reader-actor"))], requests.Of);
        Func<RequestState, string?> agent = _ => "stub-quiet";   // who read: the agent of the actor that ended it, as the unit knows it

        var requirements = DeliveryRows.Requirements("run-1", gate, [new Need("checks"), new Need("reader", Review: true)], agent, Who);
        var actors = DeliveryRows.Actors("run-1", gate, [new Need("checks"), new Need("reader", Review: true)], agent);
        var read1 = DeliveryRows.Actors("run-1", read, [new Need("checks"), new Need("reader", Review: true)], agent);

        Assert.All(requirements, r => Assert.Equal("quest", r.Subject));
        Assert.Equal(["check", "review"], requirements.Select(r => r.Class));   // a check of the tree, told from a review of the change, for those who count checks alone
        Assert.Contains(requirements, r => r.Id == "run-1/checks" && r.Offers("stop"));   // the open gate offers its stop; a requirement nothing runs for offers none
        Assert.DoesNotContain(requirements, r => r.Id == "run-1/reader" && r.Offers("stop"));
        var process = Assert.Single(actors);
        Assert.Equal(("process", Shape.Agent, RowState.Working, "quest", "checks"), (process.Kind, process.Shape, process.State, process.Subject, process.Title.Authored));
        Assert.True(process.Offers("stop"));
        var reader = Assert.Single(read1);
        Assert.Equal(("reader", RowState.Done, "stub-quiet", "stub-large"), (reader.Kind, reader.State, reader.Title.Authored, reader.Evidence.Tier));
        Assert.False(reader.Offers("stop"));
    }

    [Fact]
    public void A_requirement_is_said_a_review_by_its_attribute_and_never_by_its_name()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var run = RunState.Of([(t, new Taken("r", "quest", "work", "main", "c1", "p")), (t.AddMinutes(1), new Submitted(new Candidate("abc", "tree", "change")))], new Requests().Of);

        var rows = DeliveryRows.Requirements("run-1", run, [new Need("reader"), new Need("second", Review: true)], _ => null, Who);

        Assert.Equal(("reader", "delivery.requirement.review"), (rows[0].Title.Authored, rows[1].Title.Words!.Key));
        Assert.Equal(("delivery.requirement.check", "delivery.requirement.review"), (DeliveryWords.Requirement(new Need("reader")).Key, DeliveryWords.Requirement(new Need("reader", Review: true)).Key));
    }

    static Words Who(string? by) => new("who." + by);

    [Fact]
    public void A_review_answered_by_root_or_a_holder_says_who_answered_and_never_the_role_s_holder_alone()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var requests = new Requests();
        var answered = requests.End(requests.Ask("supervisor", "abc", "review"), Outcome.Pass, t.AddMinutes(3), by: "actor-9");
        var run = RunState.Of([(t, new Taken("r", "quest", "work", "main", "c1", "p")), (t.AddMinutes(1), new Submitted(new Candidate("abc", "tree", "change"))), (t.AddMinutes(2), answered)], requests.Of);

        var row = Assert.Single(DeliveryRows.Requirements("run-1", run, [new Need("supervisor", Review: true)], _ => null, Who));

        Assert.Equal(("delivery.evidence.review", "who.actor-9"), (row.Detail!.Words!.Key, row.Detail.Words.Parts!["by"].Key));
    }

    [Fact]
    public void A_stopped_run_has_no_gate_process_at_work_and_no_stop_on_its_open_requirement()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var taken = new Taken("r", "quest", "work", "main", "c1", "p");
        var requests = new Requests();
        var stopped = RunState.Of([(t, taken), (t.AddMinutes(1), new Submitted(new Candidate("abc", "tree", "change"))), (t.AddMinutes(2), requests.Ask("checks", "abc", key: "tree")),
            (t.AddMinutes(3), new Stopped("the owner stopped it"))], requests.Of);

        var requirements = DeliveryRows.Requirements("run-1", stopped, [new("checks")], _ => null, Who);
        var actors = DeliveryRows.Actors("run-1", stopped, [new("checks")], _ => null);

        Assert.Empty(actors);
        Assert.DoesNotContain(requirements, r => r.Offers("stop") || r.State == RowState.Working);
    }

    [Fact]
    public async Task A_red_gates_output_stands_as_a_well_under_its_requirement_for_the_rail_to_open()
    {
        using var rig = new Rig("""{ "checks": [ { "name": "checks", "run": "node gate.mjs", "minutes": 1 } ] }""", max: 2,
            files: [("gate.mjs", "console.log('first line'); console.log('broken: no ok.txt'); process.exit(1);")]);
        var (run, commit) = await rig.Build("work", "b.txt", "feature\n");
        await rig.Delivery.SubmitAsync(run, commit, Rig.Bound);
        await rig.Delivery.LookAsync(Rig.Bound);

        var rows = await rig.Rows(3);

        var requirement = Assert.Single(rows, r => r.Kind == "requirement");
        var output = Assert.Single(rows, r => r.Kind == "output");
        Assert.Equal([output.Id], requirement.Children);
        Assert.Equal((Shape.Well, "quest work"), (output.Shape, output.Subject));
        Assert.Contains("broken: no ok.txt", output.Title.Authored);
    }
}
