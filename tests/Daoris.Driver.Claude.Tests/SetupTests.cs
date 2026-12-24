using System.Text;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Testing;
using Xunit;
using static Daoris.Configuration.SetupFrom;
using static Daoris.Configuration.SetupPart;

namespace Daoris.Driver.Claude.Tests;

/// <summary>The setup a person and a project already have for Claude Code, as a launch hands it over (note 117). What Claude Code 2.1.356 does with each
/// way of handing was seen on 2026-12-23.</summary>
public sealed class SetupTests
{
    const string Home = "/people/ada", Work = "/work/garden";
    static readonly Setup Everything = new(Setup.Usual.Personal, Setup.Usual.Personal);
    readonly MemoryFiles files = new();

    async Task Has(string path, string text = "x")
    {
        await files.CreateFolderAsync(FilePath.Parse(path[..path.LastIndexOf('/')]));
        await files.WriteWholeAsync(FilePath.Parse(path), Encoding.UTF8.GetBytes(text));
    }

    sealed class Reads(MemoryFiles files) : Captures.Machine(files, new FakeProcesses(files), new MemoryPaths(), new FakeClock());

    async Task<(Launch Launch, IReadOnlyList<Brought> Found)> Launched(Setup setup, Func<RunStart, RunStart>? with = null, bool named = true)
    {
        var start = RunTests.Start with { Folder = Work, Setup = setup };
        start = with?.Invoke(start) ?? start;
        var system = new ProgramEnvironment(named ? new Dictionary<string, string> { ["USERPROFILE"] = Home.Replace('/', '\\') } : [], StringComparison.OrdinalIgnoreCase);
        await using var machine = new Reads(files);
        var carried = await Carried.ReadAsync(new(machine, system, start, default));
        return (Launch.For(start, "/account", system, carried), carried.Found);
    }

    static string[] After(Launch launch, string flag) => [.. launch.Arguments.Index().Where(a => a.Item == flag).Select(a => launch.Arguments[a.Index + 1])];
    static string[] Configs(Launch launch) => [.. launch.Arguments.Skip(launch.Arguments.IndexOf("--mcp-config") + 1).TakeWhile(a => !a.StartsWith("--", StringComparison.Ordinal))];
    static JsonElement Given(Launch launch) => JsonElement.Parse(After(launch, "--settings").Single());

    [Fact]
    public async Task A_system_that_names_no_folder_of_the_persons_is_told_of_every_part_that_was_to_come_from_it()
    {
        await Has($"{Home}/.claude/CLAUDE.md");
        await Has($"{Work}/CLAUDE.md");
        var (_, found) = await Launched(new([Instructions, Skills], [Instructions]), named: false);
        Assert.Equal([(Instructions, Personal, BroughtState.Unreadable), (Skills, Personal, BroughtState.Unreadable), (Instructions, Project, BroughtState.Here)],
            found.Select(one => (one.Part, one.From, one.State)));
        Assert.All(found.Take(2), one => Assert.Contains("no folder of the person's", one.Detail));
        Assert.DoesNotContain((await Launched(new([], [Instructions]), named: false)).Found, one => one.From == Personal);
    }

    [Fact]
    public async Task Instructions_and_skills_come_from_both_places_without_opening_their_settings()
    {
        await Has($"{Home}/.claude/CLAUDE.md");
        await Has($"{Home}/.claude/skills/tidy/SKILL.md");
        await Has($"{Home}/.claude/commands/ship.md");
        await Has($"{Work}/CLAUDE.md");
        await Has($"{Work}/.claude/rules/style.md");
        await Has($"{Work}/.claude/agents/scout.md");
        var (launch, found) = await Launched(Setup.Usual);

        Assert.Equal([Home, Work], After(launch, "--add-dir"));
        Assert.Equal("1", launch.Environment["CLAUDE_CODE_ADDITIONAL_DIRECTORIES_CLAUDE_MD"]);
        Assert.Equal([$"{Home}/.claude", $"{Work}/.claude"], After(launch, "--plugin-dir"));
        Assert.Equal([""], After(launch, "--setting-sources"));
        // The person's home is not a project of this session.
        Assert.Contains($"{Home}/CLAUDE.md", Given(launch).GetProperty("claudeMdExcludes").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal([(Instructions, Personal, "CLAUDE.md"), (Skills, Personal, "tidy"), (Skills, Personal, "ship"),
            (Instructions, Project, "CLAUDE.md"), (Instructions, Project, "rules/style.md"), (Skills, Project, "scout")], found.Select(b => (b.Part, b.From, b.Name)));
        Assert.All(found, b => Assert.Equal(BroughtState.Here, b.State));
        Assert.Equal($"{Work}/.claude/rules/style.md", found[4].Path);
    }

    [Fact]
    public async Task A_project_written_for_another_maker_still_tells_Claude_its_instructions_and_skills()
    {
        await Has($"{Work}/AGENTS.md");
        await Has($"{Work}/.agents/skills/plant/SKILL.md");
        var (launch, found) = await Launched(Setup.Usual);
        Assert.Equal([$"{Work}/AGENTS.md"], After(launch, "--append-system-prompt-file"));
        Assert.Equal([$"{Work}/.agents"], After(launch, "--plugin-dir"));
        Assert.Empty(After(launch, "--add-dir"));
        Assert.Equal(["AGENTS.md", "plant"], found.Select(b => b.Name));
    }

    [Fact]
    public async Task Tool_servers_are_handed_by_their_file_and_Daoris_s_own_comes_last()
    {
        await Has($"{Home}/.claude.json", """{ "oauthAccount": { "emailAddress": "x" }, "mcpServers": { "notes": { "command": "notes", "env": { "TOKEN": "secret" } } } }""");
        await Has($"{Work}/.mcp.json", """{ "mcpServers": { "maps": { "command": "maps" }, "daoris": { "command": "other" } } }""");
        var (launch, found) = await Launched(Everything);
        var configs = Configs(launch);
        Assert.Equal([$"{Home}/.claude.json", $"{Work}/.mcp.json"], configs[..^1]);
        // Of two servers of one name Claude Code keeps the last.
        Assert.Equal("sdk", JsonElement.Parse(configs[^1]).GetProperty("mcpServers").GetProperty("daoris").GetProperty("type").GetString());
        Assert.DoesNotContain(launch.Arguments, a => a.Contains("secret", StringComparison.Ordinal));
        Assert.Contains("--strict-mcp-config", launch.Arguments);
        Assert.Equal([("notes", BroughtState.Here), ("maps", BroughtState.Here), ("daoris", BroughtState.Unsupported)], found.Select(b => (b.Name, b.State)));
    }

    [Fact]
    public async Task A_project_s_servers_wait_to_be_chosen_and_say_that_they_are_there()
    {
        await Has($"{Work}/.mcp.json", """{ "mcpServers": { "maps": { "command": "maps" } } }""");
        await Has($"{Work}/.claude/settings.json", "{}");
        var (launch, found) = await Launched(Setup.Usual);
        Assert.Single(Configs(launch));
        Assert.Equal([(SetupPart.Mcp, "maps"), (Settings, "settings.json")], found.Select(b => (b.Part, b.Name)));
        Assert.All(found, b => Assert.Equal(BroughtState.Unchosen, b.State));
    }

    [Fact]
    public async Task Settings_come_without_what_the_role_and_its_account_decide()
    {
        await Has($"{Home}/.claude/settings.json", """
            { "model": "x", "hooks": { "Stop": [] }, "apiKeyHelper": "k", "includeCoAuthoredBy": false, "outputStyle": "brief",
              "env": { "EDITOR": "vi", "ANTHROPIC_API_KEY": "k", "SHELL": "zsh" },
              "permissions": { "allow": ["Bash"], "defaultMode": "bypassPermissions", "deny": ["Read(./.env)"] } }
            """);
        await Has($"{Work}/.claude/settings.json", """{ "outputStyle": "long", "permissions": { "deny": ["Read(./secrets)"] }, "disabledMcpjsonServers": ["maps"] }""");
        await Has($"{Work}/.mcp.json", """{ "mcpServers": { "maps": { "command": "maps" } } }""");
        // The role sets SHELL itself, and what a role sets is what counts.
        var (launch, found) = await Launched(Everything);
        var settings = Given(launch);
        Assert.Equal("long", settings.GetProperty("outputStyle").GetString());
        Assert.Equal("""{"EDITOR":"vi"}""", settings.GetProperty("env").GetRawText());
        Assert.Equal(["Read(./.env)", "Read(./secrets)"], settings.GetProperty("permissions").GetProperty("deny").EnumerateArray().Select(e => e.GetString()!));
        foreach (var gone in new[] { "model", "hooks", "apiKeyHelper", "disabledMcpjsonServers" }) Assert.False(settings.TryGetProperty(gone, out _), gone);
        foreach (var gone in new[] { "allow", "defaultMode" }) Assert.False(settings.GetProperty("permissions").TryGetProperty(gone, out _), gone);
        Assert.True(settings.GetProperty("disableAllHooks").GetBoolean());
        Assert.Contains("Bash", settings.GetProperty("permissions").GetProperty("ask").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal("maps", settings.GetProperty("deniedMcpServers")[0].GetProperty("serverName").GetString());
        Assert.Equal(["apiKeyHelper", "env.ANTHROPIC_API_KEY", "env.SHELL", "hooks", "model", "permissions.allow", "permissions.defaultMode"],
            found.Where(b => b.State == BroughtState.Role).Select(b => b.Name).Order(StringComparer.Ordinal));
        Assert.Equal(BroughtState.Unchosen, found.Single(b => b.Name == "maps").State);
    }

    [Fact]
    public async Task Plugins_that_are_on_come_from_where_they_are_installed_with_their_servers()
    {
        await Has($"{Home}/.claude/settings.json", """{ "enabledPlugins": { "tool@shop": true, "gone@shop": true, "off@shop": false } }""");
        await Has($"{Home}/.claude/plugins/installed_plugins.json", """
            { "version": 2, "plugins": { "tool@shop": [{ "scope": "user", "installPath": "C:\\plugins\\tool" }], "off@shop": [{ "scope": "user", "installPath": "/plugins/off" }] } }
            """);
        var (launch, found) = await Launched(new([SetupPart.Plugins], []));
        Assert.Equal(["C:/plugins/tool"], After(launch, "--plugin-dir"));
        // A plugin's servers are left out under it, and with no setting source nothing else comes in its place.
        Assert.DoesNotContain("--strict-mcp-config", launch.Arguments);
        Assert.Equal([("gone", BroughtState.Unreadable), ("tool", BroughtState.Here)], found.Where(b => b.Part == SetupPart.Plugins).Select(b => (b.Name, b.State)));

        (launch, _) = await Launched(new([SetupPart.Plugins], []), s => s with { Own = s.Own.With(Cell.Refused, ActClass.Other) });
        Assert.Contains("--strict-mcp-config", launch.Arguments);
    }

    [Fact]
    public async Task A_role_refused_other_tools_gets_no_server_and_sees_why()
    {
        await Has($"{Home}/.claude.json", """{ "mcpServers": { "notes": { "command": "notes" } } }""");
        var (launch, found) = await Launched(Setup.Usual, s => s with { Own = s.Own.With(Cell.Refused, ActClass.Other) });
        Assert.Single(Configs(launch));
        Assert.Equal(("notes", BroughtState.Role), (found.Single().Name, found.Single().State));
    }

    [Fact]
    public async Task A_reader_gets_the_instructions_its_role_names_and_nothing_of_the_rest_is_mentioned()
    {
        await Has($"{Work}/CLAUDE.md");
        await Has($"{Work}/.claude/skills/plant/SKILL.md");
        await Has($"{Home}/.claude/CLAUDE.md");
        var (launch, found) = await Launched(new([], [Instructions, Skills]), s => s with { ReadOnly = true });
        Assert.Equal([Work], After(launch, "--add-dir"));
        Assert.Empty(After(launch, "--plugin-dir"));
        // It has no Skill tool to use one with.
        Assert.Equal([("CLAUDE.md", BroughtState.Here), ("plant", BroughtState.Unsupported)], found.Select(b => (b.Name, b.State)));
        (launch, found) = await Launched(Setup.None, s => s with { ReadOnly = true });
        Assert.Empty(found);
        Assert.DoesNotContain("--add-dir", launch.Arguments);
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_is_a_gap_and_not_a_failed_launch()
    {
        await Has($"{Home}/.claude.json", "{ not json");
        await Has($"{Work}/.mcp.json", """{ "mcpServers": [1] }""");
        await Has($"{Home}/.claude/settings.json", """
            { // a comment and a last comma
              "outputStyle": "brief", }
            """);
        var (launch, found) = await Launched(Everything);
        Assert.Single(Configs(launch));
        Assert.Equal("brief", Given(launch).GetProperty("outputStyle").GetString());
        Assert.Equal([".claude.json", ".mcp.json"], found.Where(b => b.State == BroughtState.Unreadable).Select(b => b.Name).Order());
        Assert.All(found.Where(b => b.State == BroughtState.Unreadable), b => Assert.False(string.IsNullOrEmpty(b.Detail)));
    }
}
