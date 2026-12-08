using Daoris.Kernel.Rows;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Delivery.Tests;

[Trait("Category", "Process")]
public class RouteTests
{
    const string Token = "https://someone:a-token@example.test/org/r.git";

    /// <summary>A rig whose repository lands through the stub's route, and the session built. Its origin is fetched from a bare repository beside it (the
    /// host) and pushed to an address with a token in it on no real host; pushed to that bare folder instead, with `push` declared, where
    /// <paramref name="hosted"/> is false.</summary>
    static async Task<(Rig Rig, SessionId Run, string Commit)> Routing(Func<Bus, IRoutes> routes, bool hosted = true)
    {
        var rig = new Rig($$"""{ "delivery": { "route": "stub/land", "push": {{(hosted ? "false" : "true")}} } }""", bus: true);
        Repo.GitIn(rig.Scratch.Path, true, "clone", "-q", "--bare", rig.Repo.Folder, Host(rig));
        rig.Repo.Git("remote", "add", "origin", Host(rig));
        if (hosted) rig.Repo.Git("remote", "set-url", "--push", "origin", Token);
        rig.Routes = routes(rig.Bus!);
        rig.Open();
        var (session, commit) = await rig.Build("work", "y.txt", "y\n");
        return (rig, session, commit);
    }

    static string Host(Rig rig) => rig.Scratch.Sub("host.git");

    /// <summary>The host merges the candidate into its line, as a merged pull request: the line here does not have it yet.</summary>
    static string MergeOnHost(Rig rig, string commit)
    {
        var merged = rig.Repo.Git("commit-tree", "-p", "main", "-p", commit, "-m", "the pull request merged", $"{commit}^{{tree}}").Trim();
        rig.Repo.Git("push", "-q", Host(rig), $"{merged}:refs/heads/main");
        return merged;
    }

    /// <summary>The session's next wake on the bus, the clock moved to it: its recheck.</summary>
    static void Recheck(Rig rig, SessionId session) => rig.Clock.Now = Assert.Single(rig.Bus!.Pending("delivery.wake@1", session.Value));

    [Fact]
    public async Task A_landing_through_a_route_is_believed_only_where_the_line_holds_the_candidate_which_a_merge_on_its_host_reaches_by_the_rechecks_fetch()
    {
        var (rig, session, commit) = await Routing(bus => new StatedRoutes(bus, Outcome.Pass, "pull request 7 is open"));
        using var _ = rig;
        var routes = (StatedRoutes)rig.Routes!;

        await rig.Delivery.LandAsync(session, Rig.Id, commit, Rig.Bound);
        await rig.UntilFact(session, f => f is Blocked { On: "route" } b && b.Why.Contains("opened pull request 7"));

        Assert.Equal(new RouteCall("stub/land", Rig.Id.Value, "work", "main", commit, $"{session.Value}/{commit}", "https://example.test/org/r.git"), routes.Called);   // its push remote, its token left out
        Assert.Empty(rig.All(session).OfType<Landed>());
        Assert.Equal((Step.Land, "route"), (rig.Delivery.Judge(session).Step, rig.Delivery.Judge(session).On));
        await foreach (var change in rig.Delivery.Rows.Watch(Rig.Bound))   // the route call stands in its session's Decisions pane, with how its request ended
            if (change is Upserted { Row: { Kind: "call" } call })
            {
                Assert.Equal(("route", "stub/land", "outcome.pass", RowState.Done), (call.Class, call.Title.Words!.Args!["route"], call.Detail!.Words!.Parts!["outcome"].Key, call.State));   // the outcome is the catalogue's word
                break;
            }

        var before = rig.Repo.Git("rev-parse", "main").Trim();
        var merged = MergeOnHost(rig, commit);
        Recheck(rig, session);
        await rig.UntilEnded(session);

        Assert.Equal((merged, before), (Assert.Single(rig.All(session).OfType<Landed>()).Witness, rig.All(session).OfType<Landed>().Single().Before));   // the line here was brought to the host's, fast-forward; what landed is read from where the route was asked
        Assert.Equal(Step.Done, rig.Delivery.Judge(session).Step);
    }

    [Theory]
    [InlineData(Outcome.Pass, "pull request 7 is open")]
    [InlineData(Outcome.Pass, "pull request 7 merged as 0a1b2c3")]   // a hint: only the line lands it
    [InlineData(Outcome.Broken, "the host refused its sign-in")]   // a state it cannot read is broken, never refused
    [InlineData(Outcome.TimedOut, "it gave no answer in time")]
    public async Task A_performed_route_is_asked_its_state_once_at_each_recheck_after_1_4_and_16_minutes_then_every_16_and_any_state_but_abandoned_leaves_the_landing_waiting(Outcome state, string words)
    {
        var (rig, session, commit) = await Routing(bus => new StatedRoutes(bus, state, words));
        using var _ = rig;
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Rig.Bound);
        await rig.UntilFact(session, f => f is Blocked { On: "route" } b && b.Why.Contains("opened pull request 7"));

        var n = 0;
        foreach (var minutes in new[] { 1, 4, 16, 16 })
        {
            Assert.Equal(rig.Clock.Now + TimeSpan.FromMinutes(minutes), Assert.Single(rig.Bus!.Pending("delivery.wake@1", session.Value)));
            Recheck(rig, session);
            await rig.UntilFact(session, f => f is Blocked { On: "route" } b && b.Why.Contains(words), ++n);
        }

        Assert.Equal([RouteCall.Perform, .. Enumerable.Repeat(RouteCall.State, 4)], ((StatedRoutes)rig.Routes!).Asked);
        Assert.DoesNotContain(rig.All(session), f => f is Landed or Deciding or Stopped);
    }

    [Fact]
    public async Task A_route_that_refuses_every_perform_and_says_nothing_was_done_is_performed_again_only_at_each_recheck()
    {
        var (rig, session, commit) = await Routing(bus => new StatedRoutes(bus, Outcome.Red, "nothing was done under it", perform: Outcome.Refused));
        using var _ = rig;
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Rig.Bound);
        await rig.UntilFact(session, f => f is Blocked { On: "route" } b && b.Why.Contains("nothing was done"));

        Recheck(rig, session);
        await rig.UntilFact(session, f => f is Blocked { On: "route" } b && b.Why.Contains("nothing was done"), 2);

        Assert.Equal([RouteCall.Perform, RouteCall.State, RouteCall.Perform, RouteCall.State], ((StatedRoutes)rig.Routes!).Asked);
    }

    [Theory]
    [InlineData(Outcome.Pass)]
    [InlineData(Outcome.Red)]
    [InlineData(null)]   // nobody decides yet, and the change is merged by hand on the host
    public async Task An_abandoned_route_waits_on_the_supervisors_decision_a_yes_sending_the_builder_back_and_a_no_stopping_the_landing_while_its_recheck_still_reads_the_line(Outcome? decided)
    {
        var (rig, session, commit) = await Routing(bus => new StatedRoutes(bus, Outcome.Refused, "pull request 7 was closed without merging"));
        using var _ = rig;
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Rig.Bound);
        await rig.UntilFact(session, f => f is Blocked { On: "route" } b && b.Why.Contains("opened pull request 7"));

        Recheck(rig, session);
        await rig.UntilFact(session, f => f is Deciding);

        Assert.Equal((Step.Land, "abandoned"), (rig.Delivery.Judge(session).Step, rig.Delivery.Judge(session).On));
        var row = DeliveryRows.Describe(session.Value, LandingState.Of(rig.Log(session).Read().Select(e => (e.At, e.Fact)), rig.Bus.Request), rig.Delivery.Judge(session), 0, []);
        Assert.Equal((RowState.NeedsYou, "delivery.waits.abandoned"), (row.State, row.WaitsOn!.Words!.Key));
        Assert.Contains("closed without merging", row.WaitsOn.Words.Args!["why"]);
        Assert.Contains("closed without merging", Assert.Single(rig.Reviews.Words).Why);   // the supervisor's question, its vacancy root's
        if (decided is { } outcome)
        {
            rig.Reviews.Give("supervisor", new Said(outcome, "as decided"));
            await rig.UntilFact(session, f => f is Red or Stopped);
            var said = rig.All(session).Last(f => f is Red or Stopped);
            Assert.Contains("closed without merging", said is Red red ? red.Findings : ((Stopped)said).Reason);
            Assert.Equal(outcome == Outcome.Pass ? Step.Red : Step.Stopped, rig.Delivery.Judge(session).Step);
        }
        else
        {
            var merged = MergeOnHost(rig, commit);
            Recheck(rig, session);   // the decision's wait is rechecked too
            await rig.UntilEnded(session);
            Assert.Equal(merged, Assert.Single(rig.All(session).OfType<Landed>()).Witness);
            Assert.Equal(Delivery.Withdrawn, rig.Reviews.RequestOf("supervisor", commit, "land").End!.Evidence);   // the landing withdrew it
        }
        Assert.Equal([RouteCall.Perform, RouteCall.State], ((StatedRoutes)rig.Routes!).Asked);   // never asked again: the wait has ended
    }

    [Fact]
    public async Task A_push_remote_that_is_a_path_on_this_machine_is_a_git_block_and_nothing_is_pushed_or_performed()
    {
        var (rig, session, commit) = await Routing(bus => new StatedRoutes(bus, Outcome.Pass, ""), hosted: false);
        using var _ = rig;
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Rig.Bound);
        await rig.UntilFact(session, f => f is Blocked { On: "git" } b && b.Why.Contains("a path on this machine"));

        Assert.Empty(((StatedRoutes)rig.Routes!).Asked);
        Assert.DoesNotContain(rig.All(session), f => f is Routed);
        Assert.Equal("", Repo.GitIn(Host(rig), true, "branch", "--list", "work").Trim());   // the branch was never pushed
    }

    [Fact]
    public async Task A_host_that_died_between_asking_the_route_and_its_answer_asks_what_was_done_and_never_performs_twice()
    {
        var (rig, session, commit) = await Routing(bus => new KeyedRoutes(bus));
        using var _ = rig;
        var routes = (KeyedRoutes)rig.Routes!;
        await rig.Delivery.LandAsync(session, Rig.Id, commit, Rig.Bound);
        await rig.UntilFact(session, f => f is Blocked { On: "route" } b && b.Why.StartsWith("asked", StringComparison.Ordinal));   // performed; no answer yet

        rig.Delivery.Dispose();   // the host dies first: one that still ran would hear the end below and ask too
        rig.Bus!.End(routes.Asked[0].Request, Outcome.Broken, "the plugin's process ended with the host before it answered", Actor.Anonymous);   // as the next start ends it
        rig.Open();
        await rig.Delivery.LookAsync(Rig.Bound);
        await rig.UntilFact(session, f => f is Blocked { On: "route" } b && b.Why.Contains("pull request 7 is open"));

        var key = $"{session.Value}/{commit}";
        Assert.Equal([(RouteCall.Perform, key), (RouteCall.State, key)], routes.Asked.Select(a => (a.Kind, a.Call.Key)));
        Assert.Empty(rig.All(session).OfType<Landed>());   // the line is still the proof
    }
}

public class RouteRowTests
{
    [Fact]
    public void A_route_call_that_ended_broken_says_its_outcome_alone_and_never_the_English_of_the_job_that_ended_it()
    {
        var t = DateTimeOffset.UnixEpoch;
        var landing = LandingState.Of([(t, new Land("r", "main")), (t, new Submitted(new Candidate("c0ffee", "tree", "change"))), (t, new Routed("stub/land", "c0ffee", "perform", "rq"))], _ => null);
        var ended = new RequestState("rq", new Request("plugin:stub", t.AddMinutes(5), "landing-1"), new Reply(Outcome.Broken, "the plugin's process ended", "job", null, t), t);

        var row = DeliveryRows.Route("landing-1", landing, _ => ended)!;

        Assert.Equal(("delivery.call.ended.bare", "outcome.broken", RowState.Failed), (row.Detail!.Words!.Key, row.Detail.Words.Parts!["outcome"].Key, row.State));
    }
}

/// <summary>A route whose plugin answers at once, as the request's end on the bus: a perform as <paramref name="perform"/> says (a pass that it opened the
/// pull request), the key's state the same state each time it is asked.</summary>
sealed class StatedRoutes(Bus bus, Outcome state, string words, Outcome perform = Outcome.Pass) : IRoutes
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
        if (kind == RouteCall.Perform) bus.End(request, perform, perform == Outcome.Pass ? "opened pull request 7" : "it would not open one", asker);
        else bus.End(request, state, words, asker);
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
