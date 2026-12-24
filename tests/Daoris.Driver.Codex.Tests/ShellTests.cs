using System.Text.Json;
using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Codex.Tests;

/// <summary>Git's own settings in the shells Codex starts. How Codex 0.179.0 builds a shell's variables, what it leaves out and that its own process keeps them
/// all, was seen on 2026-12-23 with a stand-in for its model.</summary>
public sealed class ShellTests : Rows
{
    static readonly Dictionary<string, string> Given = new()
    {
        ["GIT_CONFIG_COUNT"] = "1", ["GIT_CONFIG_KEY_0"] = "safe.directory", ["GIT_CONFIG_VALUE_0"] = "/work",
    };

    static Reading Under(object policy, Launch? launch = null, Dictionary<string, string>? variables = null) =>
        Reply(Initialized((launch ?? Launching) with { StartedWith = variables ?? Given }),
            new { config = new { shell_environment_policy = policy }, origins = new { }, layers = Array.Empty<object>() });

    static JsonElement Settings(Reading ruled, string type = "ThreadStartParams") => Request(Listed(Ruled(ruled)), type).GetProperty("config");
    static Dictionary<string, string?> Set(JsonElement settings)
    {
        var policy = settings.GetProperty("shell_environment_policy");
        // Nothing of the person's own policy is said again, so all of it stays in force.
        Assert.Equal("set", Assert.Single(policy.EnumerateObject()).Name);
        return policy.GetProperty("set").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString());
    }

    public static TheoryData<string> Policies => ["""{ "ignore_default_excludes": false }""", """{ "inherit": "core" }""", """{ "exclude": ["*KEY*"] }""", """{ "filters": { "*key*": "exclude" } }"""];

    [Theory, MemberData(nameof(Policies))]
    public void A_policy_that_leaves_variables_out_is_given_the_whole_of_what_git_was_started_with(string policy)
    {
        var ruled = Under(JsonElement.Parse(policy), variables: new()
        {
            ["GIT_CONFIG_COUNT"] = "2", ["GIT_CONFIG_KEY_0"] = "user.email", ["GIT_CONFIG_VALUE_0"] = "ada@example.invalid",
            ["GIT_CONFIG_KEY_1"] = "safe.directory", ["GIT_CONFIG_VALUE_1"] = "%(prefix)//host/a=b\nc",
            ["OTHER_KEY"] = "not part of Git",
        });
        Assert.Empty(ruled.Lines);
        Assert.NotEmpty(ruled.RuleFolders);
        Assert.Equal(new()
        {
            ["GIT_CONFIG_COUNT"] = "2", ["GIT_CONFIG_KEY_0"] = "user.email", ["GIT_CONFIG_VALUE_0"] = "ada@example.invalid",
            ["GIT_CONFIG_KEY_1"] = "safe.directory", ["GIT_CONFIG_VALUE_1"] = "%(prefix)//host/a=b\nc",
        }, Set(Settings(ruled)));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "inherit": null, "ignore_default_excludes": null, "exclude": null, "set": null, "include_only": null, "filters": null }""")]
    // Git's settings are left out by name, which is the person's word.
    [InlineData("""{ "exclude": ["AWS_*", "git_config_*"] }""")]
    [InlineData("""{ "filters": { "GIT_*": "exclude" }, "inherit": "core" }""")]
    public void A_policy_that_keeps_all_or_names_git_s_settings_is_left_alone(string policy)
    {
        var ruled = Under(JsonElement.Parse(policy));
        Assert.NotEmpty(ruled.RuleFolders);
        Assert.Empty(ruled.Lines);
        Assert.False(Settings(ruled).TryGetProperty("shell_environment_policy", out _));
    }

    [Fact]
    public void Settings_of_git_the_person_wrote_there_stay_and_the_folder_follows_them()
    {
        var ruled = Under(new { set = new { GIT_CONFIG_COUNT = "1", GIT_CONFIG_KEY_0 = "user.name", GIT_CONFIG_VALUE_0 = "Ada" } });
        Assert.Equal(new() { ["GIT_CONFIG_COUNT"] = "2", ["GIT_CONFIG_KEY_1"] = "safe.directory", ["GIT_CONFIG_VALUE_1"] = "/work" }, Set(Settings(ruled)));
        // Git stops at a count it cannot read, and says so.
        ruled = Under(new { set = new { GIT_CONFIG_COUNT = "many" } });
        Assert.False(Settings(ruled).TryGetProperty("shell_environment_policy", out _));
    }

    [Fact]
    public void The_protocol_never_runs_git_to_discover_the_environment()
    {
        var ruled = Under(new { inherit = "core" }, variables: new());
        Assert.Empty(ruled.Lines);
        Assert.NotEmpty(ruled.RuleFolders);
        Assert.False(Settings(ruled).TryGetProperty("shell_environment_policy", out _));
    }

    [Fact]
    public void A_role_without_a_shell_asks_nothing() =>
        Assert.Empty(Under(new { inherit = "core" }, Launch.For(Start with { Own = OwnRules.Free.With(Cell.Refused, ActClass.Run) }, Required)).Lines);

    [Fact]
    public void A_resumed_thread_is_given_them_again_and_its_mark_does_not_hold_them()
    {
        var plain = Assert.IsType<Ready>(Assert.Single(Open(level: "disabled").Reports)).Mark!;
        var resumed = Launch.For(Start with { Mark = plain }, Required);
        Assert.Equal("1", Set(Settings(Under(new { inherit = "core" }, resumed), "ThreadResumeParams"))["GIT_CONFIG_COUNT"]);
    }
}
