using Daoris.Kernel.Rows;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Delivery.Tests;

[Trait("Category", "Process")]
public class RouteTests
{
    /// <summary>A rig whose repository lands through the stub's route, its origin an address with a token in it on no real host, and the run built.</summary>
    static async Task<(Rig Rig, RunId Run, string Commit)> Routing(Func<Bus, IRoutes> routes)
    {
        var rig = new Rig("""{ "delivery": { "route": "stub/land" } }""", bus: true);
        rig.Repo.Git("remote", "add", "origin", "https://someone:a-token@example.test/org/r.git");
        rig.Routes = routes(rig.Bus!);
        rig.Open();
        var (run, commit) = await rig.Build("work", "y.txt", "y\n");
        return (rig, run, commit);
    }

    /// <summary>The run's next wake on the bus, the clock moved to it: its recheck.</summary>
    static void Recheck(Rig rig, RunId run) => rig.Clock.Now = Assert.Single(rig.Bus!.Pending("delivery.wake@1", run.Value));

    [Fact]
    public async Task A_landing_through_a_route_is_believed_only_where_the_line_holds_the_candidate()
    {
        var (rig, run, commit) = await Routing(bus => new StatedRoutes(bus, Outcome.Pass, "pull request 7 is open"));
        using var _ = rig;
        var routes = (StatedRoutes)rig.Routes!;

        await rig.Delivery.SubmitAsync(run, commit, Rig.Bound);
        await rig.UntilFact(run, f => f is Blocked { On: "route" } b && b.Why.Contains("opened pull request 7"));

        Assert.Equal(new RouteCall("stub/land", Rig.Id.Value, "work", "main", commit, $"{run.Value}/{commit}", "https://example.test/org/r.git"), routes.Called);   // its push remote, its token left out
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

    [Theory]
    [InlineData(Outcome.Pass, "pull request 7 is open")]
    [InlineData(Outcome.Pass, "pull request 7 merged as 0a1b2c3")]   // a hint: only the line lands it
    [InlineData(Outcome.Broken, "its answer did not read")]
    [InlineData(Outcome.TimedOut, "it gave no answer in time")]
    public async Task A_performed_route_is_asked_its_state_at_each_recheck_and_any_state_but_abandoned_leaves_the_run_waiting(Outcome state, string words)
    {
        var (rig, run, commit) = await Routing(bus => new StatedRoutes(bus, state, words));
        using var _ = rig;
        await rig.Delivery.SubmitAsync(run, commit, Rig.Bound);
        await rig.UntilFact(run, f => f is Blocked { On: "route" } b && b.Why.Contains("opened pull request 7"));

        for (var n = 1; n <= 2; n++)
        {
            Recheck(rig, run);
            await rig.UntilFact(run, f => f is Blocked { On: "route" } b && b.Why.Contains(words), n);
        }

        Assert.Equal([RouteCall.Perform, RouteCall.State, RouteCall.State], ((StatedRoutes)rig.Routes!).Asked);
        Assert.DoesNotContain(rig.All(run), f => f is Landed or Deciding or Stopped);
    }

    [Theory]
    [InlineData(Outcome.Pass)]
    [InlineData(Outcome.Red)]
    public async Task An_abandoned_route_ends_the_wait_and_the_supervisor_decides_a_yes_sending_the_builder_back_and_a_no_stopping_the_run(Outcome decided)
    {
        var (rig, run, commit) = await Routing(bus => new StatedRoutes(bus, Outcome.Refused, "pull request 7 was closed without merging"));
        using var _ = rig;
        await rig.Delivery.SubmitAsync(run, commit, Rig.Bound);
        await rig.UntilFact(run, f => f is Blocked { On: "route" } b && b.Why.Contains("opened pull request 7"));

        Recheck(rig, run);
        await rig.UntilFact(run, f => f is Deciding);

        Assert.Equal((Step.Land, "abandoned"), (rig.Delivery.Judge(run).Step, rig.Delivery.Judge(run).On));
        Assert.Contains("closed without merging", Assert.Single(rig.Answerers.Words).Why);   // the supervisor's question, its vacancy the owner's
        rig.Answerers.Give("supervisor", new HolderAnswer(decided, "as decided"));
        await rig.UntilFact(run, f => f is Red or Stopped);

        var said = rig.All(run).Last(f => f is Red or Stopped);
        Assert.Contains("closed without merging", said is Red red ? red.Findings : ((Stopped)said).Reason);
        Assert.Equal(decided == Outcome.Pass ? Step.Build : Step.Stopped, rig.Delivery.Judge(run).Step);
        Assert.Equal([RouteCall.Perform, RouteCall.State], ((StatedRoutes)rig.Routes!).Asked);   // never asked again: the wait has ended
    }

    [Fact]
    public async Task A_host_that_died_between_asking_the_route_and_its_answer_asks_what_was_done_and_never_performs_twice()
    {
        var (rig, run, commit) = await Routing(bus => new KeyedRoutes(bus));
        using var _ = rig;
        var routes = (KeyedRoutes)rig.Routes!;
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

/// <summary>A route whose plugin answers at once, as the request's end on the bus: a perform that it opened the pull request, the key's state the same
/// state each time it is asked.</summary>
sealed class StatedRoutes(Bus bus, Outcome state, string words) : IRoutes
{
    public RouteCall? Called;
    public readonly List<string> Asked = [];

    public string Ask(string kind, RouteCall call, string subject, Actor asker, DateTimeOffset deadline)
    {
        lock (Asked)
        {
            Called = call;
            Asked.Add(kind);
        }
        var request = bus.Open(new Request("plugin:stub", deadline, subject), asker);
        bus.End(request, kind == RouteCall.Perform ? Outcome.Pass : state, kind == RouteCall.Perform ? "opened pull request 7" : words, asker);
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
