using Daoris.Kernel.Rows;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Delivery.Tests;

[Trait("Category", "Process")]
public class RouteTests
{
    [Fact]
    public async Task A_landing_through_a_route_is_believed_only_where_the_line_holds_the_candidate()
    {
        using var rig = new Rig("""{ "delivery": { "route": "stub/land" } }""", bus: true);
        var routes = new AnsweringRoutes(rig.Bus!);
        rig.Routes = routes;
        rig.Open();
        var (run, commit) = await rig.Build("work", "y.txt", "y\n");

        await rig.Delivery.SubmitAsync(run, commit, Rig.Bound);
        await rig.UntilFact(run, f => f is Blocked { On: "route" } b && b.Why.Contains("opened pull request 7"));

        Assert.Equal(new RouteCall("stub/land", Rig.Id.Value, "work", "main", commit, $"{run.Value}/{commit}"), routes.Called);
        Assert.Empty(rig.All(run).OfType<Landed>());
        Assert.Equal((Step.Land, "route"), (rig.Delivery.Judge(run).Step, rig.Delivery.Judge(run).On));
        await foreach (var change in rig.Delivery.Rows.Watch(Rig.Bound))   // the route call stands on its line's Calls card, with how its request ended
            if (change is Upserted { Row: { Kind: "call" } call })
            {
                Assert.Equal(("route", "stub/land", "outcome.pass", RowState.Done), (call.Class, call.Title.Words!.Args!["route"], call.Detail!.Words!.Parts!["outcome"].Key, call.State));   // the outcome is the catalogue's word
                break;
            }

        rig.Repo.Git("merge", "--no-ff", "-m", "the pull request merged", commit);   // the host merged the request
        await rig.Delivery.LookAsync(Rig.Bound);

        Assert.Equal(rig.Repo.Git("rev-parse", "main").Trim(), Assert.Single(rig.All(run).OfType<Landed>()).Witness);
        Assert.Equal(Step.Done, rig.Delivery.Judge(run).Step);
    }

    [Fact]
    public async Task A_host_that_died_between_asking_the_route_and_its_answer_asks_what_was_done_and_never_performs_twice()
    {
        using var rig = new Rig("""{ "delivery": { "route": "stub/land" } }""", bus: true);
        var routes = new KeyedRoutes(rig.Bus!);
        rig.Routes = routes;
        rig.Open();
        var (run, commit) = await rig.Build("work", "y.txt", "y\n");
        await rig.Delivery.SubmitAsync(run, commit, Rig.Bound);
        await rig.UntilFact(run, f => f is Blocked { On: "route" } b && b.Why.StartsWith("asked", StringComparison.Ordinal));   // performed; no answer yet

        rig.Delivery.Dispose();   // the host dies first: one that still ran would hear the end below and ask too
        rig.Bus!.End(routes.Asked[0].Request, Outcome.Broken, "the plugin's process ended with the host before it answered", Actor.Anonymous);   // as the next start ends it
        rig.Open();
        await rig.Delivery.LookAsync(Rig.Bound);
        await rig.UntilFact(run, f => f is Blocked { On: "route" } b && b.Why.Contains("pull request 7 is open"));

        var key = $"{run.Value}/{commit}";
        Assert.Equal([(RouteCall.Perform, key), (RouteCall.State, key)], routes.Asked.Select(a => (a.Kind, a.Call.Key)));
        Assert.Empty(rig.All(run).OfType<Landed>());   // the line is still the proof
    }
}

public class RouteRowTests
{
    [Fact]
    public void A_route_call_that_ended_broken_says_its_outcome_alone_and_never_the_English_of_the_job_that_ended_it()
    {
        var t = DateTimeOffset.UnixEpoch;
        var run = RunState.Of([(t, new Taken("r", "q1", "work", "main", "c", "p")), (t, new Submitted(new Candidate("c0ffee", "tree", "change"))), (t, new Routed("stub/land", "c0ffee", "perform", "rq"))]);
        var ended = new RequestState("rq", new Request("plugin:stub", t.AddMinutes(5), "run-1"), "delivery", new RequestEnd(Outcome.Broken, "the plugin's process ended", "job", null, t), t);

        var row = DeliveryRows.Route("run-1", run, _ => ended)!;

        Assert.Equal(("delivery.call.ended.bare", "outcome.broken", RowState.Failed), (row.Detail!.Words!.Key, row.Detail.Words.Parts!["outcome"].Key, row.State));
    }
}

/// <summary>A route whose plugin answers at once that it opened the pull request, as the request's end on the bus.</summary>
sealed class AnsweringRoutes(Bus bus) : IRoutes
{
    public RouteCall? Called;

    public string Ask(string kind, RouteCall call, string subject, Actor asker, DateTimeOffset deadline)
    {
        Called = call;
        var request = bus.Open(new Request("plugin:stub", deadline, subject), asker);
        bus.End(request, Outcome.Pass, "opened pull request 7", asker);
        return request;
    }
}

/// <summary>A route whose plugin performs under a key and never answers it (its host dies first); asked the key's state, it says what was done.</summary>
sealed class KeyedRoutes(Bus bus) : IRoutes
{
    public readonly List<(string Kind, RouteCall Call, string Request)> Asked = [];

    public string Ask(string kind, RouteCall call, string subject, Actor asker, DateTimeOffset deadline)
    {
        var request = bus.Open(new Request("plugin:stub", deadline, subject), asker);
        bool performed;
        lock (Asked)
        {
            performed = Asked.Any(a => a.Kind == RouteCall.Perform && a.Call.Key == call.Key);
            Asked.Add((kind, call, request));
        }
        if (kind == RouteCall.State) bus.End(request, performed ? Outcome.Pass : Outcome.Red, performed ? "pull request 7 is open" : "nothing was done under it", asker);
        return request;
    }
}
