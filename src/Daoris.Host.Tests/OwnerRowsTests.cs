using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Host.Tests;

public class OwnerRowsTests
{
    [Fact]
    public async Task A_composer_press_runs_the_verb_as_the_actor_who_pressed_never_as_the_owner()
    {
        using var scratch = new Scratch();
        var repo = new Repo(scratch.Sub("repo"));
        var home = new Daoris.Host.Home(scratch.Sub("home"));
        using var units = new Units(home, _ => { }, CancellationToken.None, scratch.Sub("profile"));
        var rows = new OwnerRows(home, units, new Verbs(home, units, () => { }), new SystemClock());
        var payload = JsonSerializer.SerializeToElement(new { name = "r", path = repo.Folder });

        var anonymous = await rows.PressAsync(new Daoris.Kernel.Rows.Press("composer/repository", "add", payload, null, Actor.Anonymous), CancellationToken.None);
        Assert.NotNull(anonymous.Refusal);
        Assert.Empty(home.Repositories());

        var owner = await rows.PressAsync(new Daoris.Kernel.Rows.Press("composer/repository", "add", payload, null, units.Actors.Owner), CancellationToken.None);
        Assert.Null(owner.Refusal);
        Assert.Contains("r", home.Repositories().Keys);
    }

    [Fact]
    public async Task The_anonymous_rows_verb_shows_the_units_rows_and_never_the_owners_composers()
    {
        using var scratch = new Scratch();
        var home = new Daoris.Host.Home(scratch.Sub("home"));
        using var units = new Units(home, _ => { }, CancellationToken.None, scratch.Sub("profile"));
        var verbs = new Verbs(home, units, () => { });
        var owners = new OwnerRows(home, units, verbs, new SystemClock());
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await foreach (var change in owners.Watch(bound.Token))   // the owner's own rows hold a composer
            if (change is Upserted { Row.Id: var id } && id.StartsWith("composer/", StringComparison.Ordinal)) break;

        Assert.DoesNotContain("composer/", await verbs.RunAsync("rows", [], Actor.Anonymous, bound.Token));
    }
}
