using System.Text.Json;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Agents.Tests;

/// <summary>A folder standing for a registry: `<root>/<package>/<version>/` holds a package as npm would install it, here a one-file node
/// program. No npm runs.</summary>
sealed class Published(string root)
{
    public const string Claude = "@agentclientprotocol/claude-agent-acp", Codex = "@agentclientprotocol/codex-acp";

    // What an ACP agent does with `initialize`; every method it hears is written down beside where it runs.
    const string Working = """
        const fs = require('fs'), path = require('path'), readline = require('readline');
        readline.createInterface({ input: process.stdin }).on('line', line => {
          let m; try { m = JSON.parse(line); } catch { return; }
          fs.appendFileSync(path.join(process.cwd(), 'seen.log'), m.method + '\n');
          if (m.method === 'initialize')
            process.stdout.write(JSON.stringify({ jsonrpc: '2.0', id: m.id, result: { protocolVersion: 1, agentCapabilities: {} } }) + '\n');
        });
        """;

    public const string Broken = "process.stderr.write('boom: the adapter cannot start\\n'); process.exit(3);";
    public const string Mute = "setInterval(() => { }, 1000);";

    public void Version(string package, string version, string script = Working)
    {
        var folder = Path.Combine(root, package.Replace('/', Path.DirectorySeparatorChar), version);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "package.json"), JsonSerializer.Serialize(new { name = package, version, bin = new Dictionary<string, string> { ["agent"] = "index.js" } }));
        File.WriteAllText(Path.Combine(folder, "index.js"), script);
    }
}

[Trait("Category", "Process")]
public class ToolchainTests : IDisposable
{
    static readonly AgentId Claude = AgentId.ClaudeCode;

    readonly Scratch dir = new();
    readonly Published registry;
    readonly Toolchain toolchain;
    readonly HeldProcesses held;

    public ToolchainTests()
    {
        registry = new Published(dir.Sub("registry"));
        toolchain = new Toolchain(dir.Sub("home"));
        held = new HeldProcesses(dir.Sub("records"), new FakeClock());
    }

    public void Dispose() => dir.Dispose();

    ToolchainUpdater Updater(TimeSpan? handshake = null) =>
        new(toolchain, new FolderRegistry(dir.Sub("registry")), held, new FakeClock(), handshake ?? TimeSpan.FromSeconds(30));

    string Installed(string kind, string version) => Path.Combine(dir.Sub("home"), "toolchain", kind, version);

    [Fact]
    public async Task An_update_installs_the_latest_into_the_kinds_version_folder_checks_it_by_handshake_and_records_it()
    {
        registry.Version(Published.Claude, "1.0.0");
        registry.Version(Published.Claude, "1.1.0");

        var said = await Updater().UpdateAsync(Claude, null, CancellationToken.None);

        var entry = toolchain.Entry(Claude)!;
        Assert.Equal((Published.Claude, "1.1.0"), (entry.Package, entry.Version));
        Assert.StartsWith(Installed("claude-code", "1.1.0"), toolchain.Program(Claude));
        Assert.EndsWith("index.js", toolchain.Program(Claude));
        Assert.True(File.Exists(toolchain.Program(Claude)));
        Assert.False(Directory.Exists(Installed("claude-code", "1.0.0")));
        Assert.Contains("1.1.0", said);
        Assert.True(File.Exists(Path.Combine(dir.Sub("home"), "toolchain.json")));
        // The handshake is `initialize` and nothing else: no session, no model turn.
        Assert.Equal(["initialize"], File.ReadAllLines(Path.Combine(Installed("claude-code", "1.1.0"), "seen.log")));
    }

    [Fact]
    public async Task An_update_to_a_named_version_installs_that_one_and_one_already_recorded_changes_nothing()
    {
        registry.Version(Published.Claude, "1.0.0");
        registry.Version(Published.Claude, "1.1.0");

        await Updater().UpdateAsync(Claude, "1.0.0", CancellationToken.None);
        Assert.Equal("1.0.0", toolchain.Entry(Claude)!.Version);
        var said = await Updater().UpdateAsync(Claude, "1.0.0", CancellationToken.None);

        Assert.Null(toolchain.Entry(Claude)!.Previous);
        Assert.Contains("already", said);
    }

    [Fact]
    public async Task A_handshake_that_fails_leaves_the_record_as_it_was_and_says_why()
    {
        registry.Version(Published.Claude, "1.0.0");
        registry.Version(Published.Claude, "2.0.0", Published.Broken);
        await Updater().UpdateAsync(Claude, "1.0.0", CancellationToken.None);
        var before = File.ReadAllText(Path.Combine(dir.Sub("home"), "toolchain.json"));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Updater().UpdateAsync(Claude, "2.0.0", CancellationToken.None));

        Assert.Contains("boom: the adapter cannot start", refused.Message);
        Assert.Contains("2.0.0", refused.Message);
        Assert.Equal(before, File.ReadAllText(Path.Combine(dir.Sub("home"), "toolchain.json")));
        Assert.Equal("1.0.0", toolchain.Entry(Claude)!.Version);
        Assert.False(Directory.Exists(Installed("claude-code", "2.0.0")));   // what failed is not kept
        Assert.True(Directory.Exists(Installed("claude-code", "1.0.0")));
    }

    [Fact]
    public async Task A_handshake_that_never_answers_is_ended_at_its_bound_and_leaves_the_record()
    {
        registry.Version(Published.Claude, "1.0.0", Published.Mute);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Updater(TimeSpan.FromSeconds(2)).UpdateAsync(Claude, null, CancellationToken.None));

        Assert.Contains("initialize", refused.Message);
        Assert.Null(toolchain.Entry(Claude));
    }

    [Fact]
    public async Task A_failed_install_leaves_the_record_as_it_was_and_says_what_the_installer_said()
    {
        registry.Version(Published.Claude, "1.0.0");
        await Updater().UpdateAsync(Claude, null, CancellationToken.None);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Updater().UpdateAsync(Claude, "9.9.9", CancellationToken.None));

        Assert.Contains("9.9.9", refused.Message);
        Assert.Equal("1.0.0", toolchain.Entry(Claude)!.Version);
        Assert.False(Directory.Exists(Installed("claude-code", "9.9.9")));
    }

    [Fact]
    public async Task The_previous_version_is_kept_for_a_rollback_older_ones_are_pruned_and_a_rollback_can_be_undone()
    {
        foreach (var version in new[] { "1.0.0", "1.1.0", "1.2.0" }) registry.Version(Published.Claude, version);
        foreach (var version in new[] { "1.0.0", "1.1.0", "1.2.0" }) await Updater().UpdateAsync(Claude, version, CancellationToken.None);

        Assert.False(Directory.Exists(Installed("claude-code", "1.0.0")));
        Assert.True(Directory.Exists(Installed("claude-code", "1.1.0")));
        Assert.Equal("1.1.0", toolchain.Entry(Claude)!.Previous!.Version);

        Updater().Rollback(Claude);
        Assert.Equal("1.1.0", toolchain.Entry(Claude)!.Version);
        Assert.StartsWith(Installed("claude-code", "1.1.0"), toolchain.Program(Claude));   // the next start runs it
        Assert.Equal("1.2.0", toolchain.Entry(Claude)!.Previous!.Version);

        Updater().Rollback(Claude);
        Assert.Equal("1.2.0", toolchain.Entry(Claude)!.Version);
    }

    [Fact]
    public async Task A_rollback_with_no_previous_version_says_so_and_a_kind_nobody_ships_is_refused_naming_those_that_exist()
    {
        var none = Assert.Throws<InvalidOperationException>(() => Updater().Rollback(Claude));
        Assert.Contains("claude-code", none.Message);

        var unknown = await Assert.ThrowsAsync<ArgumentException>(() => Updater().UpdateAsync(new AgentId("nobody"), null, CancellationToken.None));
        Assert.Contains("claude-code", unknown.Message);
        Assert.Contains("codex-acp", unknown.Message);
    }

    [Fact]
    public async Task An_update_of_every_kind_installs_each_kind_that_ships_as_a_package_and_a_named_version_needs_one_kind()
    {
        registry.Version(Published.Claude, "0.5.0");
        registry.Version(Published.Codex, "3.0.0");

        await Updater().UpdateAsync(null, null, CancellationToken.None);

        Assert.Equal("0.5.0", toolchain.Entry(Claude)!.Version);
        Assert.Equal("3.0.0", toolchain.Entry(AgentId.CodexAcp)!.Version);
        var many = await Assert.ThrowsAsync<ArgumentException>(() => Updater().UpdateAsync(null, "1.0.0", CancellationToken.None));
        Assert.Contains("one kind", many.Message);
    }

    [Fact]
    public void The_record_is_read_at_each_call_so_a_switch_by_another_process_is_seen_by_a_running_fleet()
    {
        Assert.Null(toolchain.Program(Claude));
        new FileStore(dir.Sub("home")).Write("toolchain", new Dictionary<string, ToolEntry> { ["claude-code"] = new("p", "1", "somewhere/acp.js") });
        Assert.Equal(Path.Combine(dir.Sub("home"), "somewhere", "acp.js"), toolchain.Program(Claude));
    }

    [Fact]
    public void A_kinds_own_cli_is_found_in_the_install_beside_its_adapter()
    {
        var install = dir.Sub("install");
        Directory.CreateDirectory(Path.Combine(install, "node_modules", "@openai", "codex", "bin"));
        File.WriteAllText(Path.Combine(install, "node_modules", "@openai", "codex", "bin", "codex.js"), "");
        var exe = Path.Combine(install, "node_modules", "@anthropic-ai", $"claude-agent-sdk-{(OperatingSystem.IsWindows() ? "win32" : "linux")}-x64");
        Directory.CreateDirectory(exe);
        File.WriteAllText(Path.Combine(exe, OperatingSystem.IsWindows() ? "claude.exe" : "claude"), "");

        Assert.EndsWith("codex.js", AgentAdapter.For(AgentId.CodexAcp)!.FindCli(install));
        Assert.StartsWith(exe, AgentAdapter.For(Claude)!.FindCli(install));
        Assert.Null(AgentAdapter.For(Claude)!.FindCli(dir.Sub("empty")));
    }

    // Found on the machine: npm's own .cmd shim names its script through a variable, which no shim reader knows, so npm is found by where it
    // lies beside node: the program is npm's own script, started as node plus that script.
    [Theory]
    [InlineData("node_modules/npm/bin/npm-cli.js")]
    [InlineData("../lib/node_modules/npm/bin/npm-cli.js")]
    public void Npm_is_found_as_its_own_script_beside_the_node_that_runs_it_and_a_folder_without_one_gives_the_bare_name(string script)
    {
        var bin = Path.Combine(dir.Sub("install"), "bin");
        Directory.CreateDirectory(bin);
        File.WriteAllText(Path.Combine(bin, OperatingSystem.IsWindows() ? "npm.cmd" : "npm"), "");
        var found = Path.GetFullPath(Path.Combine(bin, script));
        Directory.CreateDirectory(Path.GetDirectoryName(found)!);
        File.WriteAllText(found, "");

        Assert.Equal(found, NpmInstaller.Locate([dir.Sub("empty"), bin]));
        Assert.Equal("npm", NpmInstaller.Locate([dir.Sub("empty")]));
    }

    [Fact]
    public async Task A_packaged_kind_with_no_record_ends_its_start_fatal_naming_the_update_that_installs_it()
    {
        using var h = new Harness();
        var account = h.Accounts.Add(Claude, "a", h.Home("a"));

        var (_, facts) = await h.Start(h.Request("hello", agent: Claude, account: account));
        var ended = (Ended)(await facts.ThroughEnd()).Last();

        Assert.Equal(EndKind.Fatal, ended.Kind);
        Assert.Contains("agent update claude-code", ended.Raw);
    }
}
