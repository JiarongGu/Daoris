using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Host.Tests;

public class OwnerRowsTests
{
    [Fact]
    public async Task A_composer_press_runs_the_verb_as_the_actor_who_pressed_never_as_the_owner_and_the_anonymous_rows_show_no_composer()
    {
        using var scratch = new Scratch();
        var repo = new Repo(scratch.Sub("repo"));
        var home = new Daoris.Host.Home(scratch.Sub("home"));
        using var units = new Units(home, _ => { }, CancellationToken.None, scratch.Sub("profile"));
        var verbs = new Verbs(home, units, () => { });
        var rows = new OwnerRows(home, units, verbs, new SystemClock());
        var payload = JsonSerializer.SerializeToElement(new { name = "r", path = repo.Folder });
        var anonymous = await rows.PressAsync(new Daoris.Kernel.Rows.Press("composer/repository", "add", payload, null, Actor.Anonymous), Bounded.Token);
        Assert.NotNull(anonymous.Refusal);
        Assert.Empty(home.Repositories());
        var owner = await rows.PressAsync(new Daoris.Kernel.Rows.Press("composer/repository", "add", payload, null, units.Actors.Owner), Bounded.Token);
        Assert.Null(owner.Refusal);
        Assert.Contains("r", home.Repositories().Keys);
        await foreach (var change in rows.Watch(Bounded.Token)) if (change is Upserted { Row.Id: var id } && id.StartsWith("composer/", StringComparison.Ordinal)) break;   // the owner's own rows hold a composer
        Assert.DoesNotContain("composer/", await verbs.RunAsync("rows", [], Actor.Anonymous, Bounded.Token));   // the anonymous rows are the units' alone
    }

    [Fact]
    public async Task A_verb_needs_operate_whoever_types_it_a_rule_gives_it_to_a_role_and_rows_need_no_act()
    {
        using var scratch = new Scratch();
        var home = new Daoris.Host.Home(scratch.Sub("home"));
        using var units = new Units(home, _ => { }, CancellationToken.None, scratch.Sub("profile"));
        var verbs = new Verbs(home, units, () => { });
        var helper = units.Actors.Mint(ActorKind.Agent, null, false, new ActorScope("assistant"));
        var refused = await Assert.ThrowsAnyAsync<Exception>(() => verbs.RunAsync("stop", ["l", "why"], helper, Bounded.Token));
        Assert.Contains(Acts.Operate, refused.Message);
        Assert.NotNull(await verbs.RunAsync("rows", [], helper, Bounded.Token));
        await units.Work.Access.SetAsync(new Daoris.Access.Rule("assistant", Acts.Operate, null, "machine", null, Daoris.Access.Effect.Allow, null, default, ""), units.Actors.Owner, Bounded.Token);
        Assert.DoesNotContain(Acts.Operate, (await Assert.ThrowsAnyAsync<Exception>(() => verbs.RunAsync("stop", ["l", "why"], helper, Bounded.Token))).Message);   // it now reaches the verb, which finds no such line
    }
}
