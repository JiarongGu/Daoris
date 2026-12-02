using Xunit;

namespace Daoris.Kernel.Tests;

public class SeparationTests
{
    static Actor Agent(Actors actors, string vendor, Actor? from = null) =>
        actors.Mint(ActorKind.Agent, from, from is not null, new ActorScope("builder", Agent: "a-" + vendor, Vendor: vendor));

    [Fact]
    public void A_checker_of_a_makers_lineage_is_never_allowed_and_a_vendor_bars_only_a_review()
    {
        using var dir = new Scratch();
        var actors = new Actors(dir.Path, new FakeClock());
        var maker = Agent(actors, "anthropic");
        var helper = Agent(actors, "openai", maker);   // a hand-over: the maker's lineage, another vendor
        var sameVendor = Agent(actors, "anthropic");
        var other = Agent(actors, "openai");

        Assert.Equal((false, false), (Separation.Allows(helper, [maker], false), Separation.Allows(helper, [maker], true)));   // lineage, on every check
        Assert.Equal((true, false), (Separation.Allows(sameVendor, [maker], false), Separation.Allows(sameVendor, [maker], true)));   // vendor, on a review only
        Assert.True(Separation.Allows(other, [maker], true));
        Assert.Equal((false, true), (Separation.Allows("anthropic", [maker], true), Separation.Allows("openai", [maker], true)));   // a holder not yet started has only its vendor
        Assert.True(Separation.Allows((string?)null, [maker], true));   // no agent behind it, no vendor to bar
    }
}
