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
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Codex.Tests;

/// <summary>The setup a person and a project already have for Codex, as a launch hands it over (note 117). What Codex 0.179.0 does with each way of handing
/// was seen on 2026-12-23, against a stand-in for its model.</summary>
public sealed class SetupTests : Rows
{
    const string Home = "/people/ada", Work = "/work";
    static readonly Setup Everything = new(Setup.Usual.Personal, Setup.Usual.Personal);
    readonly MemoryFiles files = new();

    async Task Has(string path, string text = "x")
    {
        await files.CreateFolderAsync(FilePath.Parse(path[..path.LastIndexOf('/')]));
        await files.WriteWholeAsync(FilePath.Parse(path), Encoding.UTF8.GetBytes(text));
    }

    sealed class Reads(MemoryFiles files) : Captures.Machine(files, new FakeProcesses(files), new MemoryPaths(), new FakeClock());

    /// <param name="account">The home the account's own sign-in is in.</param>
    async Task<Launch> Launched(Setup setup, string account = "/cast", Func<RunStart, RunStart>? with = null)
    {
        var start = Start with { Setup = setup, Env = Start.Env.SetItem("codex_home", account) };
        start = with?.Invoke(start) ?? start;
        var system = new ProgramEnvironment(new Dictionary<string, string> { ["USERPROFILE"] = Home.Replace('/', '\\'), ["GARDEN_KEY"] = "filled" }, StringComparison.OrdinalIgnoreCase);
        await using var machine = new Reads(files);
        return Launch.For(start, system, await Carried.ReadAsync(new(machine, system, start, default), account, system.Start(start.Env), windows: true));
    }

    static Reading Began(Launch launch, object config, params object[] layers) => Reply(
        Reply(Codec.Open(launch, "tree"), new { codexHome = launch.Environment[Launch.AccountHome], platformFamily = "windows", platformOs = "windows", userAgent = "codex" }),
        new { config, origins = new { }, layers });

    static object User(string home, object config) => Layer(new { type = "user", file = home + "/config.toml" }, config);
    static object InProject(string folder, object config, string? off = null) => Layer(new { type = "project", dotCodexFolder = folder + "/.codex" }, config, off);

    /// <summary>The answer to the read of the person's own folder, which Codex takes for a project's.</summary>
    static Reading Person(Reading asked, object config)
    {
        var request = JsonElement.Parse(asked.Lines.Last());
        Assert.Equal(("config/read", Home), (request.GetProperty("method").GetString(), request.GetProperty("params").GetProperty("cwd").GetString()));
        return Reply(asked, new { config = new { }, origins = new { }, layers = new[] { InProject(Home, config, "not trusted") } });
    }

    static JsonElement Given(Reading start) => Request(start, "ThreadStartParams");
    static JsonElement Servers(Reading start) => Given(start).GetProperty("config").GetProperty("mcp_servers");
    static object Server(string name, string? status = null, object? error = null) => new
    {
        name, authStatus = "unsupported", resources = Array.Empty<object>(), resourceTemplates = Array.Empty<object>(), tools = new { }, runtimeStatus = status, error,
    };
    static (SetupPart, SetupFrom, string, BroughtState)[] Told(IEnumerable<Brought>? brought) => [.. (brought ?? []).Select(b => (b.Part, b.From, b.Name, b.State))];
    static Ready Opened(Reading listed) => Assert.IsType<Ready>(Assert.Single(listed.Reports));

    [Fact]
    public async Task The_person_s_own_folder_is_read_for_its_setup_where_the_account_signs_in_elsewhere()
    {
        await Has($"{Home}/.codex/AGENTS.md", "Write plainly.");
        await Has($"{Home}/.codex/skills/tidy/SKILL.md");
        await Has($"{Home}/.codex/auth.json", "secret");
        var launch = await Launched(Setup.Usual);
        var asked = Began(launch, new { });
        var ruled = Ruled(Person(asked, new
        {
            developer_instructions = "Name the file.", model = "other", approval_policy = "never", model_verbosity = "low",
            mcp_servers = new { notes = new { command = "notes", env = new { TOKEN = "secret" }, url = (string?)null } },
        }));
        // The folder of its skills is told to Codex before they are listed.
        var roots = JsonElement.Parse(ruled.Lines[0]);
        Assert.Equal(("skills/extraRoots/set", $"{Home}/.codex/skills"), (roots.GetProperty("method").GetString(), roots.GetProperty("params").GetProperty("extraRoots")[0].GetString()));
        var start = Listed(Codec.Read(ruled.State, ReplyLine(roots, new { })) with { Lines = ruled.Lines }, ("tidy", $"{Home}/.codex/skills/tidy/SKILL.md", "user"));

        var given = Given(start);
        Assert.Equal("Write plainly.\n\nName the file.", given.GetProperty("developerInstructions").GetString());
        Assert.Equal("low", given.GetProperty("config").GetProperty("model_verbosity").GetString());
        // The role's own choices are not the person's configuration to make.
        Assert.False(given.GetProperty("config").TryGetProperty("approval_policy", out _));
        Assert.Equal(Start.Cast.Model, given.GetProperty("model").GetString());
        var notes = Servers(start).GetProperty("notes");
        Assert.Equal(("notes", "secret", "approve"), (notes.GetProperty("command").GetString(), notes.GetProperty("env").GetProperty("TOKEN").GetString(),
            notes.GetProperty("default_tools_approval_mode").GetString()));
        Assert.False(notes.TryGetProperty("url", out _));
        // A secret goes over the pipe, never into what the machine records of the start.
        Assert.DoesNotContain(launch.Arguments.Concat(launch.Environment.Values), text => text.Contains("secret", StringComparison.Ordinal));

        var ready = Opened(Reply(Thread(start), new { data = new[] { Server("notes", "connected") } }));
        Assert.Equal([(Instructions, Personal, "AGENTS.md", BroughtState.Here), (Instructions, Personal, "developer_instructions", BroughtState.Here),
            (Settings, Personal, "config.toml", BroughtState.Here), (Settings, Personal, "model", BroughtState.Role), (Settings, Personal, "approval_policy", BroughtState.Role),
            (Skills, Personal, "tidy", BroughtState.Here), (SetupPart.Mcp, Personal, "notes", BroughtState.Here)], Told(ready.Brought));
        Assert.Equal($"{Home}/.codex/AGENTS.md", ready.Brought![0].Path);
    }

    [Fact]
    public async Task The_person_s_own_word_on_a_shell_s_variables_goes_over_with_git_s_settings_beside_it()
    {
        var launch = (await Launched(Setup.Usual)) with { StartedWith = new Dictionary<string, string> {
            ["GIT_CONFIG_COUNT"] = "1", ["GIT_CONFIG_KEY_0"] = "safe.directory", ["GIT_CONFIG_VALUE_0"] = "/work" } };
        var ruled = Person(Began(launch, new { }), new { shell_environment_policy = new { inherit = "core", set = new { TREE = "oak" } } });
        Assert.Empty(ruled.Lines);
        var policy = Given(Listed(Ruled(ruled))).GetProperty("config").GetProperty("shell_environment_policy");
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(new
        {
            inherit = "core", set = new { TREE = "oak", GIT_CONFIG_COUNT = "1", GIT_CONFIG_KEY_0 = "safe.directory", GIT_CONFIG_VALUE_0 = "/work" },
        }), policy), policy.GetRawText());
    }

    [Fact]
    public async Task An_account_signed_in_at_the_person_s_own_folder_has_its_setup_already_and_what_is_not_chosen_there_is_switched_off()
    {
        await Has($"{Home}/.codex/AGENTS.md");
        var home = $"{Home}/.codex";
        object config = new { developer_instructions = "", mcp_servers = new { notes = new { command = "notes" } } };
        object[] layers = [User(home, new { developer_instructions = "Name the file.", model_verbosity = "low", mcp_servers = new { notes = new { command = "notes" } } })];

        var usual = await Launched(Setup.Usual, home);
        Assert.DoesNotContain("features.plugins=false", usual.Arguments);
        var start = Listed(Ruled(Began(usual, config, layers)));
        // The home's own file is read by Codex itself, and the launch empties the other so that it is handed over by choice.
        Assert.Contains("developer_instructions=\"\"", usual.Arguments);
        Assert.Equal("Name the file.", Given(start).GetProperty("developerInstructions").GetString());
        Assert.False(Servers(start).GetProperty("notes").TryGetProperty("command", out _));
        Assert.False(Servers(start).GetProperty("notes").TryGetProperty("enabled", out _));

        var bare = await Launched(Setup.None, home);
        Assert.Contains("features.plugins=false", bare.Arguments);
        Assert.Contains("project_doc_max_bytes=0", bare.Arguments);
        start = Listed(Ruled(Began(bare, config, layers)), ("tidy", $"{home}/skills/tidy/SKILL.md", "user"), ("plant", "/work/.agents/skills/plant/SKILL.md", "repo"),
            ("imagegen", $"{home}/skills/.system/imagegen/SKILL.md", "system"));
        Assert.False(Given(start).TryGetProperty("developerInstructions", out _));
        Assert.False(Servers(start).GetProperty("notes").GetProperty("enabled").GetBoolean());
        var off = Given(start).GetProperty("config").GetProperty("skills").GetProperty("config").EnumerateArray().Select(s => s.GetProperty("path").GetString());
        Assert.Equal([$"{home}/skills/tidy/SKILL.md", "/work/.agents/skills/plant/SKILL.md"], off);
        var ready = Opened(Reply(Thread(start, sources: [$"{home}/AGENTS.md"]), new { data = new[] { Server("notes", "disabled") } }));
        // Codex reads the account's own file for every session, so a role that did not choose it is told of it.
        Assert.Contains((Instructions, Personal, "AGENTS.md", BroughtState.Always), Told(ready.Brought));
        Assert.Contains((SetupPart.Mcp, Personal, "notes", BroughtState.Unchosen), Told(ready.Brought));
        Assert.Contains((Skills, Project, "plant", BroughtState.Unchosen), Told(ready.Brought));
    }

    [Fact]
    public async Task A_project_tells_its_instructions_and_skills_and_its_servers_wait_to_be_chosen()
    {
        await Has($"{Work}/CLAUDE.md");
        await Has($"{Work}/.claude/skills/plant/SKILL.md");
        await Has($"{Work}/.mcp.json", """{ "mcpServers": { "maps": { "command": "maps", "env": { "KEY": "${GARDEN_KEY}" } }, "site": { "type": "http", "url": "https://maps.example", "headers": { "K": "${NONE:-v}" } }, "old": { "type": "sse", "url": "https://old.example" } } }""");
        object layer = InProject(Work, new { mcp_servers = new { trees = new { command = "trees" } } }, "not trusted");

        var usual = await Launched(Setup.Usual);
        Assert.Contains("project_doc_fallback_filenames=[\"CLAUDE.md\"]", usual.Arguments);
        var ruled = Ruled(Person(Began(usual, new { }, layer), new { }));
        Assert.Equal($"{Work}/.claude/skills", JsonElement.Parse(ruled.Lines[0]).GetProperty("params").GetProperty("extraRoots")[0].GetString());
        var start = Listed(Codec.Read(ruled.State, ReplyLine(JsonElement.Parse(ruled.Lines[0]), new { })) with { Lines = ruled.Lines });
        Assert.False(Given(start).GetProperty("config").TryGetProperty("mcp_servers", out _));
        var ready = Opened(Reply(Thread(start, sources: [$"{Work}/CLAUDE.md"]), new { data = Array.Empty<object>() }));
        Assert.Contains((Instructions, Project, "CLAUDE.md", BroughtState.Here), Told(ready.Brought));
        foreach (var name in new[] { "maps", "site", "old", "trees" }) Assert.Contains((SetupPart.Mcp, Project, name, BroughtState.Unchosen), Told(ready.Brought));

        ruled = Ruled(Person(Began(await Launched(Everything), new { }, layer), new { }));
        start = Listed(Codec.Read(ruled.State, ReplyLine(JsonElement.Parse(ruled.Lines[0]), new { })) with { Lines = ruled.Lines });
        // Codex passes over a project's settings until they are trusted there. The choice here is that word for its servers.
        Assert.Equal(["trees", "maps", "site"], Servers(start).EnumerateObject().Select(s => s.Name));
        Assert.Equal("filled", Servers(start).GetProperty("maps").GetProperty("env").GetProperty("KEY").GetString());
        Assert.Equal("v", Servers(start).GetProperty("site").GetProperty("http_headers").GetProperty("K").GetString());
        ready = Opened(Reply(Thread(start), new { data = new[] { Server("trees", "connected"), Server("maps", "failed", "no such program"), Server("site", "connected") } }));
        Assert.Contains((SetupPart.Mcp, Project, "old", BroughtState.Unsupported), Told(ready.Brought));
        var maps = ready.Brought!.Single(b => b.Name == "maps");
        Assert.Equal((BroughtState.Failed, "no such program"), (maps.State, maps.Detail));
    }

    [Fact]
    public async Task A_reader_is_given_and_told_of_what_its_own_role_names_and_nothing_else()
    {
        await Has($"{Home}/.codex/AGENTS.md");
        await Has($"{Work}/AGENTS.md");
        await Has($"{Work}/.mcp.json", """{ "mcpServers": { "maps": { "command": "maps" } } }""");
        var layer = User("/cast", new { developer_instructions = "Praise it.", mcp_servers = new { notes = new { command = "notes" } } });
        var config = new { developer_instructions = "", mcp_servers = new { notes = new { command = "notes" } } };
        RunStart Reader(RunStart start) => start with { ReadOnly = true };

        var launch = await Launched(Setup.None, with: Reader);
        Assert.Contains("project_doc_max_bytes=0", launch.Arguments);
        var start = Listed(Ruled(Began(launch, config, layer)), ("tidy", $"{Home}/.agents/skills/tidy/SKILL.md", "user"));
        Assert.False(Given(start).TryGetProperty("developerInstructions", out _));
        Assert.False(Servers(start).GetProperty("notes").GetProperty("enabled").GetBoolean());
        Assert.Single(Given(start).GetProperty("config").GetProperty("skills").GetProperty("config").EnumerateArray());
        Assert.Null(Opened(Reply(Thread(start, policy: "never"), new { data = Array.Empty<object>() })).Brought is { Count: > 0 } told ? string.Join(", ", told) : null);
        // Instructions it was not given are no slip to pass over.
        Assert.IsType<RunEnded>(Thread(start, policy: "never", sources: [$"{Work}/AGENTS.md"]).Reports[^1]);

        start = Listed(Ruled(Began(await Launched(new([], [Instructions]), with: Reader), config, layer)));
        Assert.Equal([(Instructions, Project, "AGENTS.md", BroughtState.Here)],
            Told(Opened(Reply(Thread(start, policy: "never", sources: [$"{Work}/AGENTS.md"]), new { data = Array.Empty<object>() })).Brought));
    }

    [Fact]
    public async Task What_the_person_s_folder_cannot_give_is_told_and_the_thread_opens()
    {
        var asked = Began(await Launched(Setup.Usual), new { });
        var id = JsonElement.Parse(asked.Lines.Last()).GetProperty("id").GetString();
        var start = Listed(Ruled(Codec.Read(asked.State, JsonSerializer.Serialize(new { id, error = new { code = -1, message = "bad line 3" } }))));
        var ready = Opened(Reply(Thread(start), new { data = Array.Empty<object>() }));
        Assert.Equal(new Brought(Settings, Personal, "config.toml", $"{Home}/.codex/config.toml", BroughtState.Unreadable, "bad line 3"), Assert.Single(ready.Brought!));
    }

    [Fact]
    public async Task A_server_still_starting_is_asked_about_again_and_the_opening_waits_no_longer_than_it_is_worth()
    {
        await Has($"{Work}/.mcp.json", """{ "mcpServers": { "maps": { "command": "maps" } } }""");
        var start = Listed(Ruled(Person(Began(await Launched(Everything), new { }), new { })));
        var waits = Reply(Thread(start), new { data = new[] { Server("maps", "starting") } });
        Assert.True(waits.Starting);
        Assert.Empty(waits.Reports);
        var ready = Opened(Reply(Codec.AskServers(waits.State), new { data = new[] { Server("maps", "connected") } }));
        Assert.Equal((BroughtState.Here, null), (ready.Brought!.Single().State, ready.Brought!.Single().Detail));
        // The run gives up asking, and says how far the server had come.
        Assert.Equal("starting", Opened(Codec.Opened(waits.State)).Brought!.Single().Detail);
    }

    [Fact]
    public async Task A_role_without_other_tools_is_given_no_server()
    {
        await Has($"{Work}/.mcp.json", """{ "mcpServers": { "maps": { "command": "maps" } } }""");
        var launch = await Launched(Everything, with: start => start with { Own = OwnRules.Free.With(Cell.Refused, ActClass.Other) });
        var start = Listed(Ruled(Person(Began(launch, new { }), new { })));
        Assert.False(Given(start).GetProperty("config").TryGetProperty("mcp_servers", out _));
        Assert.Equal([(SetupPart.Mcp, Project, "maps", BroughtState.Role)], Told(Opened(Reply(Thread(start), new { data = Array.Empty<object>() })).Brought));
    }

    [Fact]
    public async Task A_thread_goes_on_when_the_setup_s_words_change_and_begins_again_when_the_choice_does()
    {
        await Has($"{Home}/.codex/AGENTS.md", "Write plainly.");
        async Task<string?> Mark(Setup setup)
        {
            var start = Listed(Ruled(Person(Began(await Launched(setup), new { }), new { })));
            return Opened(Reply(Thread(start), new { data = Array.Empty<object>() })).Mark;
        }
        var before = await Mark(Setup.Usual);
        await Has($"{Home}/.codex/AGENTS.md", "Write in verse.");
        Assert.Equal(before, await Mark(Setup.Usual));
        Assert.NotEqual(before, await Mark(Everything));
    }
}
