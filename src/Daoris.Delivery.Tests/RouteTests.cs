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

        Assert.Equal(new RouteCall("stub/land", Rig.Id.Value, "work", "main", commit), routes.Called);
        Assert.Empty(rig.All(run).OfType<Landed>());
        Assert.Equal((Step.Land, "route"), (rig.Delivery.Judge(run).Step, rig.Delivery.Judge(run).On));

        rig.Repo.Git("merge", "--no-ff", "-m", "the pull request merged", commit);   // the host merged the request
        await rig.Delivery.LookAsync(Rig.Bound);

        Assert.Equal(rig.Repo.Git("rev-parse", "main").Trim(), Assert.Single(rig.All(run).OfType<Landed>()).Witness);
        Assert.Equal(Step.Done, rig.Delivery.Judge(run).Step);
    }
}

/// <summary>A route whose plugin answers at once that it opened the pull request, as the request's end on the bus.</summary>
sealed class AnsweringRoutes(Bus bus) : IRoutes
{
    public RouteCall? Called;

    public string Perform(RouteCall call, string subject, Actor asker, DateTimeOffset deadline)
    {
        Called = call;
        var request = bus.Open(new Request("plugin:stub", deadline, subject), asker);
        bus.End(request, Outcome.Pass, "opened pull request 7", asker);
        return request;
    }
}
