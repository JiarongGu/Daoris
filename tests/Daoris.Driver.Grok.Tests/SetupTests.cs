using System.Text;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Driver.Acp;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
using static Daoris.Configuration.SetupFrom;
using static Daoris.Configuration.SetupPart;
using static Daoris.Driver.Grok.Tests.Wire;

namespace Daoris.Driver.Grok.Tests;

/// <summary>The setup a person and a project already have for Grok, as a launch hands it over (note 117). Which switch leaves out what was seen with
/// `grok inspect` 1.0.112 on 2026-12-23. What a session does with rules, folders and servers it is given is from its guide.</summary>
public sealed class SetupTests
{
    const string Home = "/people/ada", Work = "/work";
    static readonly Setup Everything = new(Configuration.Setup.Usual.Personal, Configuration.Setup.Usual.Personal);
    readonly MemoryFiles files = new();

    async Task Has(string path, string text = "x")
    {
        await files.CreateFolderAsync(FilePath.Parse(path[..path.LastIndexOf('/')]));
        await files.WriteWholeAsync(FilePath.Parse(path), Encoding.UTF8.GetBytes(text));
    }

    sealed class Reads(MemoryFiles files) : Captures.Machine(files, new FakeProcesses(files), new MemoryPaths(), new FakeClock());

    async Task<(Launch Launch, AcpSetup Session)> Launched(Setup setup, string? account = null)
    {
        var start = Wire.Start with { Setup = setup };
        if (account is not null) start = start with { Env = start.Env.Add(Launch.Home, account) };
        var system = new ProgramEnvironment(new Dictionary<string, string> { ["USERPROFILE"] = Home.Replace('/', '\\'), ["GARDEN_KEY"] = "filled" }, StringComparison.OrdinalIgnoreCase);
        await using var machine = new Reads(files);
        var carried = await Carried.ReadAsync(new(machine, system, start, default), system.Start(start.Env), StringComparer.OrdinalIgnoreCase);
        return (Launch.For(start, system, carried), carried.Session);
    }

    static (SetupPart, SetupFrom, string, BroughtState)[] Told(IEnumerable<Brought> brought) => [.. brought.Select(b => (b.Part, b.From, b.Name, b.State))];
    static string[] Folders(Launch launch) => [.. launch.Arguments.Index().Where(a => a.Item == "--plugin-dir").Select(a => launch.Arguments[a.Index + 1])];

    async Task Everywhere()
    {
        await Has($"{Home}/.grok/AGENTS.md", "Write plainly.");
        await Has($"{Home}/.grok/rules/tone.md", "No haste.");
        await Has($"{Home}/.grok/skills/tidy/SKILL.md");
        await Has($"{Home}/.grok/config.toml", "[mcp_servers.notes]\ncommand = \"notes\"\n[mcp_servers.notes.env]\nTOKEN = \"secret\"\n[mcp_servers.off]\nenabled = false\n[plugins]\nenabled = [\"tool\"]\n");
        await Has($"{Home}/.claude/CLAUDE.md", "Claude's.");
        await Has($"{Home}/.claude/skills/ship/SKILL.md");
        await Has($"{Home}/.claude.json", """{ "mcpServers": { "maps": { "command": "maps" } } }""");
        await Has($"{Home}/.agents/skills/shared/SKILL.md");
    }

    [Fact]
    public async Task Grok_reads_the_person_s_own_folders_itself_and_leaves_out_what_the_role_did_not_choose()
    {
        await Everywhere();
        var (launch, session) = await Launched(Configuration.Setup.Usual);
        Assert.Equal("1", launch.Environment["GROK_FOLDER_TRUST"]);
        Assert.Equal(["GROK_CLAUDE_HOOKS_ENABLED", "GROK_CURSOR_HOOKS_ENABLED"], launch.Environment.Where(e => e.Value == "false").Select(e => e.Key).Order());
        Assert.Empty(Folders(launch));
        Assert.Null(session.Meta);
        Assert.All(session.Found, b => Assert.Equal(BroughtState.Here, b.State));
        Assert.Equal(["AGENTS.md", "CLAUDE.md", "config.toml", "maps", "notes", "rules/tone.md", "shared", "ship", "tidy", "tool"], session.Found.Select(b => b.Name).Order(StringComparer.Ordinal));

        (launch, session) = await Launched(new([Instructions], []));
        Assert.Equal(["GROK_CLAUDE_HOOKS_ENABLED", "GROK_CLAUDE_MCPS_ENABLED", "GROK_CLAUDE_SKILLS_ENABLED"],
            launch.Environment.Where(e => e.Value == "false" && e.Key.Contains("CLAUDE")).Select(e => e.Key).Order());
        // Another maker's folder has a switch. Grok's own home and the shared one have none.
        Assert.Equal(BroughtState.Unchosen, session.Found.Single(b => b.Name == "ship").State);
        Assert.Equal(BroughtState.Unchosen, session.Found.Single(b => b.Name == "maps").State);
        foreach (var name in new[] { "tidy", "shared", "notes", "tool", "config.toml" }) Assert.Equal(BroughtState.Always, session.Found.Single(b => b.Name == name).State);
    }

    // A person can have turned Grok's memory of other sessions on. A role that left its settings out, and a run that only sums up, start without it.
    [Fact]
    public async Task What_Grok_remembers_of_other_sessions_stays_out_where_its_settings_were_not_chosen()
    {
        await Everywhere();
        foreach (var setup in new Setup[] { new([Instructions], []), Configuration.Setup.None })
            Assert.Equal("0", (await Launched(setup)).Launch.Environment["GROK_MEMORY"]);
        Assert.DoesNotContain("GROK_MEMORY", (await Launched(Configuration.Setup.Usual)).Launch.Environment.Keys);
    }

    [Fact]
    public async Task An_account_signed_in_elsewhere_is_handed_the_person_s_instructions_and_skills_and_told_what_it_cannot_have()
    {
        await Everywhere();
        var (launch, session) = await Launched(Configuration.Setup.Usual, "/accounts/day");
        Assert.Equal("/accounts/day", launch.Environment["GROK_HOME"]);
        Assert.Equal("Write plainly.\n\nNo haste.", session.Meta!["rules"]!.ToString());
        Assert.Equal([$"{Home}/.grok"], Folders(launch));
        foreach (var name in new[] { "notes", "tool", "config.toml" }) Assert.Equal(BroughtState.Unsupported, session.Found.Single(b => b.Name == name).State);
        Assert.DoesNotContain(session.Found, b => b.Name == "off");
        Assert.DoesNotContain(launch.Arguments.Concat(launch.Environment.Values), text => text.Contains("secret", StringComparison.Ordinal));
    }

    [Fact]
    public async Task What_the_person_turned_off_in_Grok_stays_off_and_is_not_told_as_brought()
    {
        await Everywhere();
        await Has($"{Home}/.grok/config.toml", "[compat.claude]\nskills = false\n");
        var (launch, session) = await Launched(Configuration.Setup.Usual);
        Assert.DoesNotContain("GROK_CLAUDE_SKILLS_ENABLED", launch.Environment.Keys);
        Assert.DoesNotContain(session.Found, b => b.Name == "ship");
        Assert.Contains(session.Found, b => b.Name == "CLAUDE.md");
    }

    [Fact]
    public async Task A_project_Grok_does_not_trust_is_handed_over_by_choice()
    {
        await Has($"{Work}/AGENTS.md", "Plant in rows.");
        await Has($"{Work}/CLAUDE.md", "Plant in rows.");
        await Has($"{Work}/.claude/rules/water.md", "Water at dusk.");
        await Has($"{Work}/.claude/skills/plant/SKILL.md");
        await Has($"{Work}/.agents/commands/ship.md");
        await Has($"{Work}/.grok/config.toml", "[mcp_servers.\"trees.v2\"]\ncommand = \"trees\"\n");
        await Has($"{Work}/.mcp.json", """{ "mcpServers": { "maps": { "command": "maps", "args": ["-v"], "env": { "KEY": "${GARDEN_KEY}" } }, "site": { "type": "http", "url": "https://maps.example", "headers": { "K": "v" } }, "daoris": { "command": "other" }, "odd": { "type": "ws", "url": "ws://x" } } }""");

        var (launch, session) = await Launched(Configuration.Setup.Usual);
        // The same words in two files are told once.
        Assert.Equal("Plant in rows.\n\nWater at dusk.", session.Meta!["rules"]!.ToString());
        Assert.Equal([$"{Work}/.agents", $"{Work}/.claude"], Folders(launch));
        Assert.Empty(session.Servers);
        foreach (var name in new[] { "maps", "site", "trees.v2" }) Assert.Contains((SetupPart.Mcp, Project, name, BroughtState.Unchosen), Told(session.Found));

        (_, session) = await Launched(Everything);
        Assert.Equal("""[{"name":"maps","command":"maps","args":["-v"],"env":[{"name":"KEY","value":"filled"}]},{"type":"http","name":"site","url":"https://maps.example","headers":[{"name":"K","value":"v"}]}]""",
            JsonSerializer.Serialize(session.Servers));
        // A server of Daoris's own name would hide its tools, and Grok's own form is read by Grok alone.
        foreach (var name in new[] { "daoris", "odd", "trees.v2" }) Assert.Contains((SetupPart.Mcp, Project, name, BroughtState.Unsupported), Told(session.Found));
    }

    [Fact]
    public async Task A_project_the_person_trusts_in_Grok_is_read_by_Grok_and_a_role_that_did_not_choose_it_is_told_so()
    {
        await Has($"{Work}/AGENTS.md");
        await Has($"{Work}/.agents/skills/plant/SKILL.md");
        await Has($"{Work}/.claude/skills/ship/SKILL.md");
        await Has($"{Home}/.grok/trusted_folders.toml", "[folders.'\\work']\ntrusted = true\ndecided_at = 1\n");
        var (launch, session) = await Launched(Configuration.Setup.Usual);
        Assert.Null(session.Meta);
        Assert.Empty(Folders(launch));
        Assert.All(session.Found, b => Assert.Equal(BroughtState.Here, b.State));

        (_, session) = await Launched(new([Skills], []));
        Assert.All(session.Found, b => Assert.Equal(BroughtState.Always, b.State));
        // With the person's skills off the switch covers the project's folder too, so a chosen one is handed over.
        (launch, _) = await Launched(new([], [Skills]));
        Assert.Equal([$"{Work}/.claude"], Folders(launch));
    }

    static AcpSession Session(AcpSetup setup, params object[] servers) => new(Wire.Start, new GrokDialect(), "tree", servers) { Setup = setup };
    static AcpSetup Serving(params string[] names) => new([.. names.Select(name => new Brought(SetupPart.Mcp, Project, name))])
        { Servers = [.. names.Select(name => new System.Text.Json.Nodes.JsonObject { ["name"] = name, ["command"] = name })], Meta = new() { ["rules"] = "Plant in rows." } };
    static string Status(string name, string status) => Fill("""{"method":"_x.ai/mcp/server_status","params":{"name":"@NAME@","status":"@STATUS@","reason":"no such program"}}""", ("@NAME@", name), ("@STATUS@", status));

    [Fact]
    public void A_session_is_given_the_setup_and_a_server_of_it_that_fails_ends_nothing()
    {
        var acp = Session(Serving("maps", "notes"));
        acp.Open();
        var asked = Sent(acp.Read(Initialized), "session/new").GetProperty("params");
        Assert.Equal("Plant in rows.", asked.GetProperty("_meta").GetProperty("rules").GetString());
        Assert.Equal(["maps", "notes"], asked.GetProperty("mcpServers").EnumerateArray().Select(s => s.GetProperty("name").GetString()));
        acp.Read(Created());
        Assert.Empty(acp.Read(Configured(3)).Publish);
        Assert.True(acp.Joining);
        Assert.Empty(acp.Read(Status("maps", "failed")).Publish);
        var ready = acp.Read(Status("notes", "ready"));
        Assert.Null(ready.Lost);
        Assert.Equal([new(SetupPart.Mcp, Project, "maps", null, BroughtState.Failed, "no such program"), new(SetupPart.Mcp, Project, "notes")],
            Assert.IsType<Report.Ready>(Assert.Single(ready.Publish)).Brought);
        Assert.False(acp.Joining);
    }

    [Fact]
    public void A_slow_server_joins_later_and_a_kind_the_program_cannot_reach_is_told()
    {
        var acp = Session(Serving("maps"));
        acp.Open();
        acp.Read(Initialized);
        acp.Read(Created());
        acp.Read(Configured(3));
        Assert.Equal("starting", Assert.IsType<Report.Ready>(Assert.Single(acp.Join().Publish)).Brought.Single().Detail);

        var setup = Serving("site") with { Servers = [new() { ["type"] = "http", ["name"] = "site", ["url"] = "https://maps.example" }] };
        acp = Session(setup);
        acp.Open();
        Assert.Empty(Sent(acp.Read(Initialized.Replace("\"http\":true", "\"http\":false")), "session/new").GetProperty("params").GetProperty("mcpServers").EnumerateArray());
        acp.Read(Created());
        Assert.Equal(BroughtState.Unsupported, Assert.IsType<Report.Ready>(Assert.Single(acp.Read(Configured(3)).Publish)).Brought.Single().State);
    }
}
