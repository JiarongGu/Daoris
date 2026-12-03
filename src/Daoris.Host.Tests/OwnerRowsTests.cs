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
        var rows = new OwnerRows(home, units, new Verbs(home, units, () => [], () => { }), new SystemClock());
        var payload = JsonSerializer.SerializeToElement(new { name = "r", path = repo.Folder });

        var anonymous = await rows.PressAsync(new Daoris.Kernel.Rows.Press("composer/repository", "add", payload, null, Actor.Anonymous), CancellationToken.None);
        Assert.NotNull(anonymous.Refusal);
        Assert.Empty(home.Repositories());

        var owner = await rows.PressAsync(new Daoris.Kernel.Rows.Press("composer/repository", "add", payload, null, units.Actors.Owner), CancellationToken.None);
        Assert.Null(owner.Refusal);
        Assert.Contains("r", home.Repositories().Keys);
    }
}
