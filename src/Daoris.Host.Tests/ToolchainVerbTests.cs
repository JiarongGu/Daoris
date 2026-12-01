using System.Text.Json.Nodes;
using Xunit;

namespace Daoris.Host.Tests;

/// <summary>The owner's door to the agents' toolchain: `agent update` and `agent rollback` over the real pipe, installing from a folder that
/// stands for a registry (no npm runs).</summary>
[Trait("Category", "Process")]
public class ToolchainVerbTests
{
    const string Claude = "@agentclientprotocol/claude-agent-acp";

    static JsonObject Entry(Home home) => JsonNode.Parse(home.Toolchain)!["claude-code"]!.AsObject();

    [Fact]
    public async Task Agent_update_installs_the_latest_checks_it_and_records_it_and_a_named_version_and_a_rollback_follow()
    {
        using var home = new Home();
        home.Publish(Claude, "1.0.0");
        home.Publish(Claude, "1.1.0");
        await home.ServeAsync(home.FromRegistry);

        var said = await home.OkAsync("agent", "update", "claude-code");
        Assert.Contains("1.1.0", said);
        Assert.Equal(("1.1.0", Claude), (Entry(home)["version"]!.GetValue<string>(), Entry(home)["package"]!.GetValue<string>()));
        Assert.True(File.Exists(Path.Combine(home.Folder, Entry(home)["path"]!.GetValue<string>())));

        await home.OkAsync("agent", "update", "claude-code", "--version", "1.0.0");
        Assert.Equal("1.0.0", Entry(home)["version"]!.GetValue<string>());
        Assert.Equal("1.1.0", Entry(home)["previous"]!["version"]!.GetValue<string>());

        await home.OkAsync("agent", "rollback", "claude-code");
        Assert.Equal("1.1.0", Entry(home)["version"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_failed_install_or_handshake_exits_1_with_its_words_and_leaves_the_record()
    {
        using var home = new Home();
        home.Publish(Claude, "1.0.0");
        home.Publish(Claude, "2.0.0", broken: true);
        await home.ServeAsync(home.FromRegistry);
        await home.OkAsync("agent", "update", "claude-code", "--version", "1.0.0");
        var before = home.Toolchain;

        var broken = await home.SeatAsync("agent", "update", "claude-code", "--version", "2.0.0");
        var missing = await home.SeatAsync("agent", "update", "claude-code", "--version", "9.9.9");

        Assert.False(broken["ok"]!.GetValue<bool>());
        Assert.Contains("boom: the adapter cannot start", broken["text"]!.GetValue<string>());
        Assert.False(missing["ok"]!.GetValue<bool>());
        Assert.Contains("9.9.9", missing["text"]!.GetValue<string>());
        Assert.Equal(before, home.Toolchain);
    }

    [Fact]
    public async Task The_update_is_the_act_agent_version_judged_by_work_and_a_role_the_policy_names_answers_it_first()
    {
        using var home = new Home();
        home.Publish(Claude, "1.0.0");
        await home.ServeAsync(home.FromRegistry);
        Assert.Contains("1.0.0", await home.OkAsync("agent", "update", "claude-code"));   // the seed passes it

        var proposed = await home.OkAsync("policy", "propose", "agent.version:machine:role:reviewer");
        var parts = proposed.Trim().Split(' ');   // proposal <id> digest <digest>
        await home.OkAsync("policy", "accept", parts[1], parts[3]);
        home.Publish(Claude, "1.1.0");
        var refused = await home.SeatAsync("agent", "update", "claude-code");

        Assert.False(refused["ok"]!.GetValue<bool>());
        Assert.Contains("reviewer", refused["text"]!.GetValue<string>());
        Assert.Equal("1.0.0", Entry(home)["version"]!.GetValue<string>());
    }

    [Fact]
    public async Task An_unknown_kind_is_refused_naming_the_kinds_that_ship()
    {
        using var home = new Home();
        await home.ServeAsync(home.FromRegistry);

        var unknown = await home.SeatAsync("agent", "update", "nobody");

        Assert.False(unknown["ok"]!.GetValue<bool>());
        Assert.Contains("claude-code", unknown["text"]!.GetValue<string>());
        Assert.Contains("codex-acp", unknown["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task An_update_from_the_command_line_is_anonymous_and_refused_as_the_seats()
    {
        using var home = new Home();
        home.Publish(Claude, "1.0.0");
        await home.ServeAsync(home.FromRegistry);

        var anonymous = await home.RunAsync("agent", "update", "claude-code");

        Assert.Equal(1, anonymous.Exit);
        Assert.Contains("seat", anonymous.Error);
        Assert.False(File.Exists(Path.Combine(home.Folder, "toolchain.json")) && home.Toolchain.Contains("1.0.0"));
    }
}
