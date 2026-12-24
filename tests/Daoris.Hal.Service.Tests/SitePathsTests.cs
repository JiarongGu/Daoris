using Daoris.Hal.Protocol;
using Xunit;

namespace Daoris.Hal.Service.Tests;

public sealed class SitePathsTests
{
    static readonly SitePaths Garden = new("wsl:1", "/people/me", [new("C:", "/mnt/c"), new("//wsl.localhost/Garden", ""), new("//wsl$/Garden", "")]);

    [Theory]
    [InlineData("C:/Profiles/me/a b", "/mnt/c/Profiles/me/a b")]
    [InlineData("c:/work", "/mnt/c/work")]
    [InlineData("C:/", "/mnt/c")]
    [InlineData("//wsl.localhost/Garden/people/me", "/people/me")]
    [InlineData("//wsl$/garden/people/me", "/people/me")]
    [InlineData("//wsl.localhost/Garden", "/")]
    [InlineData("//wsl.localhost/Gardener/home", null)]
    [InlineData("D:/work", null)]
    public void A_folder_of_this_system_has_the_name_the_site_opens_it_by_or_none(string host, string? site) => Assert.Equal(site, Garden.ToSite(host));

    [Theory]
    [InlineData("/mnt/c/Profiles/me", "C:/Profiles/me")]
    [InlineData("/mnt/c", "C:/")]
    [InlineData("/mnt/cache/a", "//wsl.localhost/Garden/mnt/cache/a")]
    [InlineData("/people/me", "//wsl.localhost/Garden/people/me")]
    [InlineData("/", "//wsl.localhost/Garden")]
    [InlineData("src/a.txt", "src/a.txt")]
    public void A_path_of_the_site_has_the_name_this_system_opens_it_by(string site, string host) => Assert.Equal(host, Garden.ToHost(site));

    [Theory]
    [InlineData("~/.codex", "/people/me/.codex")]
    [InlineData("~", "/people/me")]
    [InlineData("~other/x", "~other/x")]
    [InlineData("a~/x", "a~/x")]
    public void Only_the_owners_home_is_written_short(string value, string whole) => Assert.Equal(whole, Garden.Expand(value));
}
