using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Delivery.Tests;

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
