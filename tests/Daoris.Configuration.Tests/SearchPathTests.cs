using System.Text;
using Daoris.Runtime;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

/// <summary>A session finds its maker's program by the person's own search path, unless a setting names another.</summary>
public sealed class SearchPathTests
{
    const string Machine = $"{Scope.Folder}/machine.json";

    static async Task<Rig> Open(string settings, Func<string?> path) =>
        await Rig.Open(await Rig.Holding((Machine, Encoding.UTF8.GetBytes(settings))), searchPath: path);

    static string Settings(string account = "{}", string role = "{}", string? site = null) => $$"""
        { "version": 1, "accounts": { "alpha": [{ "name": "me", {{(site is null ? "" : $"\"site\": \"{site}\", ")}}"env": {{account}} }] },
          "roles": { "builder": { "env": {{role}}, "cast": { "provider": "alpha" } } } }
        """;

    [Theory]
    [InlineData("{}", "{}", null, "PATH=/mine/bin")]
    [InlineData("{}", """{"PATH":"/role"}""", null, "PATH=/role")]
    [InlineData("""{"Path":"/account"}""", """{"PATH":"/role"}""", null, "Path=/account")]   // one variable on this system, however it is written
    [InlineData("{}", "{}", "hill:1", "")]   // a site has its own
    public async Task A_session_is_given_the_persons_search_path_only_where_no_setting_names_one(string account, string role, string? site, string expected)
    {
        await using var rig = await Open(Settings(account, role, site), () => "/mine/bin");
        foreach (var given in new[] { await rig.Served(Prepare, "session=s attempt=1 role=builder"), await rig.Served(Explain, "role=builder") })
            Assert.Equal(expected, string.Join(" ", Given.FromBody(given.Body).Env.Select(e => $"{e.Key}={e.Value}")));
    }

    [Fact]
    public async Task What_the_person_installed_since_is_found_by_the_next_session_and_no_setting_is_said_to_have_named_it()
    {
        var path = "/before";
        await using var rig = await Open(Settings(), () => path);
        await rig.Served(Prepare, "session=s attempt=1 role=builder");
        path = "/after";
        var next = Given.FromBody((await rig.Served(Prepare, "session=t attempt=1 role=builder")).Body);
        Assert.Equal("/after", next.Env["PATH"]);
        var explained = Given.FromBody((await rig.Served(Explain, "role=builder")).Body);
        Assert.DoesNotContain("env.PATH", explained.Origins!.Keys);
    }

    [Fact]
    public async Task A_host_with_no_search_path_to_offer_adds_none()
    {
        await using var rig = await Open(Settings(), () => null);
        Assert.Empty(Given.FromBody((await rig.Served(Prepare, "session=s attempt=1 role=builder")).Body).Env);
    }
}
