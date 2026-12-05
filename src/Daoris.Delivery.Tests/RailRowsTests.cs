using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Delivery.Tests;

/// <summary>What a session tells the session rail: its requirements about its session, what works for it (an open gate's process, the reader) as actors, and the output of a gate.</summary>
public class RailRowsTests
{
    [Fact]
    public void A_landing_names_its_session_on_each_requirement_and_what_works_for_it_as_actors_an_open_gate_a_process_with_a_stop_and_the_reader_the_agent_that_read()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var candidate = new Candidate("abc", "tree", "change");
        var taken = new Land("r", "main");
        var requests = new Requests();
        var gate = LandingState.Of([(t, taken), (t.AddMinutes(1), new Submitted(candidate)), (t.AddMinutes(2), requests.Ask("checks", "abc", key: "tree"))], requests.Of);
        var read = LandingState.Of([(t, taken), (t.AddMinutes(1), new Submitted(candidate)),
            (t.AddMinutes(2), requests.End(requests.Ask("reader", "abc", key: "change", answerer: "role:reader"), Outcome.Pass, t.AddMinutes(3), tier: "stub-large", by: "reader-actor"))], requests.Of);
        Func<RequestState, string?> agent = _ => "stub-second";   // who read: the agent of the actor that ended it, as the unit knows it

        var requirements = DeliveryRows.Requirements("landing-1", gate, [new Need("checks"), new Need("reader", Review: true)], agent, Who);
        var actors = DeliveryRows.Actors("landing-1", gate, [new Need("checks"), new Need("reader", Review: true)], agent);
        var read1 = DeliveryRows.Actors("landing-1", read, [new Need("checks"), new Need("reader", Review: true)], agent);

        Assert.All(requirements, r => Assert.Equal("landing-1", r.Subject));
        Assert.Equal(["check", "review"], requirements.Select(r => r.Class));   // a check of the tree, told from a review of the change, for those who count checks alone
        Assert.Contains(requirements, r => r.Id == "landing-1/checks" && r.Offers("stop"));   // the open gate offers its stop; a requirement nothing runs for offers none
        Assert.DoesNotContain(requirements, r => r.Id == "landing-1/reader" && r.Offers("stop"));
        var process = Assert.Single(actors);
        Assert.Equal(("process", Shape.Agent, RowState.Working, "landing-1", "checks"), (process.Kind, process.Shape, process.State, process.Subject, process.Title.Authored));
        Assert.True(process.Offers("stop"));
        var reader = Assert.Single(read1);
        Assert.Equal(("reader", RowState.Done, "stub-second", "stub-large"), (reader.Kind, reader.State, reader.Title.Authored, reader.Evidence.Tier));
        Assert.False(reader.Offers("stop"));
    }

    static Words Who(string? by) => new("who." + by);

    [Fact]
    public void A_review_is_told_by_its_attribute_and_never_its_name_and_says_who_answered_and_never_the_role_s_holder_alone()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var requests = new Requests();
        var answered = requests.End(requests.Ask("supervisor", "abc", "review"), Outcome.Pass, t.AddMinutes(3), by: "actor-9");
        var landing = LandingState.Of([(t, new Land("r", "main")), (t.AddMinutes(1), new Submitted(new Candidate("abc", "tree", "change"))), (t.AddMinutes(2), answered)], requests.Of);

        var rows = DeliveryRows.Requirements("landing-1", landing, [new Need("reader"), new Need("supervisor", Review: true)], _ => null, Who);

        Assert.Equal(("reader", "delivery.requirement.review"), (rows[0].Title.Authored, rows[1].Title.Words!.Key));   // a check named reader is a check
        Assert.Equal(("delivery.evidence.review", "who.actor-9"), (rows[1].Detail!.Words!.Key, rows[1].Detail!.Words!.Parts!["by"].Key));
    }

    [Fact]
    public void The_built_in_reading_is_named_by_the_checkers_role_word_never_by_its_id()
    {
        var words = DeliveryWords.Requirement(new Need("reader", Review: true));
        Assert.Equal(("delivery.requirement.review", "role.reader"), (words.Key, words.Parts!["name"].Key));
        Assert.Equal("role.reader", DeliveryWords.Waiting("reader").Parts!["name"].Key);
        Assert.Equal("deploy", DeliveryWords.Waiting("deploy").Args!["name"]);   // a check a workspace named stands as written
    }

    [Fact]
    public void A_stopped_landing_has_no_gate_process_at_work_and_no_stop_on_its_open_requirement()
    {
        var t = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var taken = new Land("r", "main");
        var requests = new Requests();
        var stopped = LandingState.Of([(t, taken), (t.AddMinutes(1), new Submitted(new Candidate("abc", "tree", "change"))), (t.AddMinutes(2), requests.Ask("checks", "abc", key: "tree")),
            (t.AddMinutes(3), new Stopped("root stopped it"))], requests.Of);

        var requirements = DeliveryRows.Requirements("landing-1", stopped, [new("checks")], _ => null, Who);
        var actors = DeliveryRows.Actors("landing-1", stopped, [new("checks")], _ => null);

        Assert.Empty(actors);
        Assert.DoesNotContain(requirements, r => r.Offers("stop") || r.State == RowState.Working);
    }

    [Fact]
    public async Task A_red_gates_output_stands_as_a_well_under_its_requirement_for_the_rail_to_open()
    {
        using var rig = new Rig("""{ "checks": [ { "name": "checks", "run": "node gate.mjs", "minutes": 1 } ] }""",
            files: [("gate.mjs", "console.log('first line'); console.log('broken: no ok.txt'); process.exit(1);")]);
        var (session, commit) = await rig.Build("work", "b.txt", "feature\n");
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Rig.Bound);
        await rig.Delivery.LookAsync(Rig.Bound);

        var rows = await rig.RowsUntil(all => all.Any(r => r.Kind == "output") && all.Any(r => r.Kind == "requirement" && r.Children.Count > 0));   // the output stands once the gate's process has ended, which the load decides

        var requirement = Assert.Single(rows, r => r.Kind == "requirement");
        var output = Assert.Single(rows, r => r.Kind == "output");
        Assert.Equal([output.Id], requirement.Children);
        Assert.Equal((Shape.Well, "work"), (output.Shape, output.Subject));
        Assert.Contains("broken: no ok.txt", output.Title.Authored);
    }
}
