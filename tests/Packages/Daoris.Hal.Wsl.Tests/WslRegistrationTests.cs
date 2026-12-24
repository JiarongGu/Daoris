using Xunit;

namespace Daoris.Hal.Wsl.Tests;

public sealed class WslRegistrationTests
{
    [Fact]
    public void The_site_supplies_its_own_way_to_reach_a_local_listener_without_the_address_in_the_command()
    {
        var read = WslSites.Reading.Of("banner\n#\nHOME=/home/a\0PATH=/bin\0\n#\nroot //wsl.localhost/Garden\n#\n", "#", "Garden", []);
        Assert.NotNull(read);
        Assert.Equal(["/bin/sh", "-c"], read.Site.LoopbackGet!.Take(2));
        Assert.Contains("read -r", read.Site.LoopbackGet![2]);
    }

    [Fact]
    public void An_account_follows_a_rename_and_never_another_installation_with_the_old_name()
    {
        Site chosen = new("wsl:1", "Garden");
        Site[] sites = [chosen];
        var wsl = new WslSites(_ => throw new InvalidOperationException(), TimeProvider.System, "wsl.exe", () => sites, () => []);
        var id = Assert.Single(wsl.List()).Id;
        sites = [new("wsl:2", "Garden"), chosen with { Name = "Spring Garden" }];
        var start = new StartSpec("agent", [], new Dictionary<string, string>(), FilePath.Parse("/people/me"));
        var command = Assert.IsType<StartSpec>(wsl.For(id, start).Command);
        Assert.Equal("Spring Garden", command.Arguments[1]);

        sites = [sites[0]];
        Assert.Equal(StartFailure.NotFound, wsl.For(id, start).Refused?.Why);
    }
}
