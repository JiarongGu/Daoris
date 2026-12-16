using System.Text.Json;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Drivers.Tests;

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
        held = new HeldProcesses(dir.Sub("records"));
    }

    public void Dispose() => dir.Dispose();

    ToolchainUpdater Updater(TimeSpan? handshake = null) =>
        new(toolchain, new FolderRegistry(dir.Sub("registry")), held, new FakeClock(), handshake ?? TimeSpan.FromSeconds(30));

    string Installed(string kind, string version) => Path.Combine(dir.Sub("home"), "toolchain", kind, version);

    // A driver built for one version runs only that one: an update takes the pin, and another version named is refused before anything installs.
    [Fact]
    public async Task A_pinned_kind_refuses_another_version_with_words_and_installs_nothing()
    {
        var gemini = new AgentId("gemini-cli");

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Updater().UpdateAsync(gemini, "0.73.0", CancellationToken.None));

        Assert.Contains("0.72.1", refused.Message);
        Assert.Null(toolchain.Entry(gemini));
        Assert.False(Directory.Exists(Installed("gemini-cli", "0.73.0")));
    }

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

    // An installer that holds each install until it is let go.
    sealed class Holding(IToolInstaller inner) : IToolInstaller
    {
        public readonly TaskCompletionSource Go = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Entered;
        public Task<string> LatestAsync(string package, CancellationToken ct) => inner.LatestAsync(package, ct);
        public async Task<string> InstallAsync(string package, string version, string folder, CancellationToken ct)
        {
            Interlocked.Increment(ref Entered);
            Started.TrySetResult();
            await Go.Task.WaitAsync(ct).WaitAsync(Harness.Guard);
            return await inner.InstallAsync(package, version, folder, ct);
        }
    }

    // Two updates of one kind (a console `agent update` and a sign-in's install) never race: they go one at a time, and the second finds the first's recorded.
    [Fact]
    public async Task An_update_to_a_named_version_installs_that_one_and_one_already_recorded_changes_nothing_even_when_both_run_at_once()
    {
        registry.Version(Published.Claude, "1.0.0");
        registry.Version(Published.Claude, "1.1.0");
        var installer = new Holding(new FolderRegistry(dir.Sub("registry")));
        var updater = new ToolchainUpdater(toolchain, installer, held, new FakeClock(), TimeSpan.FromSeconds(30));

        var both = new[] { updater.UpdateAsync(Claude, "1.0.0", CancellationToken.None), updater.UpdateAsync(Claude, "1.0.0", CancellationToken.None) };
        await installer.Started.Task.WaitAsync(Harness.Guard);
        var entered = installer.Entered;
        installer.Go.SetResult();

        Assert.Equal((1, "claude-code is already at 1.0.0"), (entered, (await Task.WhenAll(both))[1]));
        Assert.Equal(("1.0.0", null), (toolchain.Entry(Claude)!.Version, toolchain.Entry(Claude)!.Previous));
    }

    // The owner cancels an install that is running: it stops, and neither a record nor a folder of it is left.
    [Fact]
    public async Task A_cancelled_install_leaves_no_record_and_no_folder_of_it()
    {
        registry.Version(Published.Claude, "1.0.0");
        var installer = new Holding(new FolderRegistry(dir.Sub("registry")));
        var updater = new ToolchainUpdater(toolchain, installer, held, new FakeClock(), TimeSpan.FromSeconds(30));
        using var cancel = new CancellationTokenSource();

        var updating = updater.UpdateAsync(Claude, "1.0.0", cancel.Token);
        await installer.Started.Task.WaitAsync(Harness.Guard);
        cancel.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => updating);
        Assert.Null(toolchain.Entry(Claude));
        Assert.False(Directory.Exists(Installed("claude-code", "1.0.0")));
    }

    // A handshake that fails, or never answers and is ended at its bound, leaves the record as it was and says why.
    [Fact]
    public async Task A_handshake_that_fails_or_never_answers_leaves_the_record_as_it_was_and_says_why()
    {
        registry.Version(Published.Claude, "1.0.0");
        registry.Version(Published.Claude, "2.0.0", Published.Broken);
        registry.Version(Published.Claude, "3.0.0", Published.Mute);
        await Updater().UpdateAsync(Claude, "1.0.0", CancellationToken.None);
        var before = File.ReadAllText(Path.Combine(dir.Sub("home"), "toolchain.json"));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Updater().UpdateAsync(Claude, "2.0.0", CancellationToken.None));
        var mute = await Assert.ThrowsAsync<InvalidOperationException>(() => Updater(TimeSpan.Zero).UpdateAsync(Claude, "3.0.0", CancellationToken.None));

        Assert.Contains("boom: the adapter cannot start", refused.Message);
        Assert.Contains("2.0.0", refused.Message);
        Assert.Contains("initialize", mute.Message);
        Assert.Equal(before, File.ReadAllText(Path.Combine(dir.Sub("home"), "toolchain.json")));
        Assert.Equal("1.0.0", toolchain.Entry(Claude)!.Version);
        Assert.False(Directory.Exists(Installed("claude-code", "2.0.0")));   // what failed is not kept
        Assert.True(Directory.Exists(Installed("claude-code", "1.0.0")));
    }

    [Fact]
    public async Task A_failed_install_leaves_the_record_as_it_was_and_says_what_the_installer_said()
    {
        registry.Version(Published.Claude, "1.0.0");
        await Updater().UpdateAsync(Claude, null, CancellationToken.None);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Updater().UpdateAsync(Claude, "9.9.9", CancellationToken.None));

        Assert.Equal((true, "1.0.0", false), (refused.Message.Contains("9.9.9"), toolchain.Entry(Claude)!.Version, Directory.Exists(Installed("claude-code", "9.9.9"))));
    }

    [Fact]
    public async Task The_previous_version_is_kept_for_a_rollback_older_ones_are_pruned_a_rollback_can_be_undone_and_one_with_none_kept_says_so()
    {
        Assert.Contains("claude-code", (await Assert.ThrowsAsync<InvalidOperationException>(() => Updater().RollbackAsync(Claude, CancellationToken.None))).Message);   // none kept yet
        foreach (var version in new[] { "1.0.0", "1.1.0", "1.2.0" }) registry.Version(Published.Claude, version);
        foreach (var version in new[] { "1.0.0", "1.1.0", "1.2.0" }) await Updater().UpdateAsync(Claude, version, CancellationToken.None);

        Assert.False(Directory.Exists(Installed("claude-code", "1.0.0")));
        Assert.True(Directory.Exists(Installed("claude-code", "1.1.0")));
        Assert.Equal("1.1.0", toolchain.Entry(Claude)!.Previous!.Version);

        await Updater().RollbackAsync(Claude, CancellationToken.None);
        Assert.Equal("1.1.0", toolchain.Entry(Claude)!.Version);
        Assert.StartsWith(Installed("claude-code", "1.1.0"), toolchain.Program(Claude));   // the next start runs it
        Assert.Equal("1.2.0", toolchain.Entry(Claude)!.Previous!.Version);

        await Updater().RollbackAsync(Claude, CancellationToken.None);
        Assert.Equal("1.2.0", toolchain.Entry(Claude)!.Version);
    }

    [Fact]
    public async Task An_update_of_every_kind_installs_each_kind_that_ships_as_a_package_a_named_version_needs_one_kind_and_a_kind_nobody_ships_is_refused_naming_them()
    {
        var unknown = await Assert.ThrowsAsync<ArgumentException>(() => Updater().UpdateAsync(new AgentId("nobody"), null, CancellationToken.None));
        Assert.Equal((true, true), (unknown.Message.Contains("claude-code"), unknown.Message.Contains("codex-acp")));
        registry.Version(Published.Claude, "0.5.0");
        registry.Version(Published.Codex, "3.0.0");
        registry.Version("@google/gemini-cli", "0.72.1");
        registry.Version("@google/gemini-cli", "0.73.0");

        await Updater().UpdateAsync(null, null, CancellationToken.None);

        Assert.Equal("0.5.0", toolchain.Entry(Claude)!.Version);
        Assert.Equal("3.0.0", toolchain.Entry(AgentId.CodexAcp)!.Version);
        Assert.Equal("0.72.1", toolchain.Entry(new AgentId("gemini-cli"))!.Version);   // a pinned kind takes its pin, never the newest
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

    // A version is a folder name and an npm argument: only a plain semver is one, from root's press or from the registry alike.
    sealed class SaysLatest(string version) : IToolInstaller
    {
        public Task<string> LatestAsync(string package, CancellationToken ct) => Task.FromResult(version);
        public Task<string> InstallAsync(string package, string version, string folder, CancellationToken ct) => throw new InvalidOperationException("must not install");
    }

    string Sentinel()
    {
        var file = Path.Combine(dir.Sub("home"), "x", "keep.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "mine");
        return file;
    }

    [Theory]
    [InlineData("../../x")]
    [InlineData("latest")]
    [InlineData("^1")]
    [InlineData("1.0")]
    [InlineData("1.0.0/../../x")]
    [InlineData("1.0.0\n")]
    public async Task A_version_that_is_not_a_plain_semver_is_refused_and_nothing_is_deleted(string version)
    {
        registry.Version(Published.Claude, "1.0.0");
        await Updater().UpdateAsync(Claude, "1.0.0", CancellationToken.None);
        var sentinel = Sentinel();
        var before = File.ReadAllText(Path.Combine(dir.Sub("home"), "toolchain.json"));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Updater().UpdateAsync(Claude, version, CancellationToken.None));

        Assert.Contains("version", refused.Message);
        Assert.True(File.Exists(sentinel));
        Assert.True(Directory.Exists(Installed("claude-code", "1.0.0")));
        Assert.Equal(before, File.ReadAllText(Path.Combine(dir.Sub("home"), "toolchain.json")));
    }

    [Fact]
    public async Task An_absolute_path_as_the_version_and_a_latest_the_registry_names_that_is_not_a_plain_semver_are_refused_and_nothing_is_deleted()
    {
        var victim = dir.Sub("victim");
        Directory.CreateDirectory(victim);
        File.WriteAllText(Path.Combine(victim, "keep.txt"), "mine");
        var sentinel = Sentinel();
        var updater = new ToolchainUpdater(toolchain, new SaysLatest("../../x"), held, new FakeClock(), TimeSpan.FromSeconds(30));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Updater().UpdateAsync(Claude, victim, CancellationToken.None));
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => updater.UpdateAsync(Claude, null, CancellationToken.None));   // as a named one is

        Assert.Contains("version", refused.Message);
        Assert.Equal((true, true), (File.Exists(Path.Combine(victim, "keep.txt")), File.Exists(sentinel)));
    }

    [Fact]
    public async Task A_version_a_running_agent_uses_is_kept_through_updates_and_pruned_at_the_first_update_after_it_ends()
    {
        foreach (var version in new[] { "1.0.0", "1.1.0", "1.2.0", "1.3.0" }) registry.Version(Published.Claude, version);
        await Updater().UpdateAsync(Claude, "1.0.0", CancellationToken.None);
        await using var live = held.Start(new ProcessSpec(toolchain.Program(Claude)!, [], dir.Path, new Dictionary<string, string?>(), false, null), "agent:claude-code:a");

        await Updater().UpdateAsync(Claude, "1.1.0", CancellationToken.None);
        await Updater().UpdateAsync(Claude, "1.2.0", CancellationToken.None);
        Assert.True(Directory.Exists(Installed("claude-code", "1.0.0")));   // an agent still runs from it

        await live.EndTreeAsync();
        await live.Exited.WaitAsync(TimeSpan.FromSeconds(30));
        await Updater().UpdateAsync(Claude, "1.3.0", CancellationToken.None);

        Assert.False(Directory.Exists(Installed("claude-code", "1.0.0")));
        Assert.False(Directory.Exists(Installed("claude-code", "1.1.0")));
        Assert.True(Directory.Exists(Installed("claude-code", "1.2.0")));   // the previous
    }

    [Fact]
    public void A_path_is_kept_relative_unless_it_lies_outside_the_home_and_a_name_that_merely_begins_with_dots_is_inside()
    {
        var home = dir.Sub("home");
        Assert.Equal("..odd/p.js", toolchain.Kept(Path.Combine(home, "..odd", "p.js")));
        Assert.Equal("a/b.js", toolchain.Kept(Path.Combine(home, "a", "b.js")));
        var outside = Path.Combine(dir.Path, "elsewhere", "p.js");
        Assert.Equal(outside, toolchain.Kept(outside));
    }

    [Fact]
    public async Task A_rollback_shakes_hands_with_the_previous_version_first_and_refuses_changing_nothing_when_it_fails()
    {
        registry.Version(Published.Claude, "1.0.0");
        registry.Version(Published.Claude, "1.1.0");
        await Updater().UpdateAsync(Claude, "1.0.0", CancellationToken.None);
        await Updater().UpdateAsync(Claude, "1.1.0", CancellationToken.None);
        File.WriteAllText(Path.Combine(Installed("claude-code", "1.0.0"), "node_modules", "@agentclientprotocol", "claude-agent-acp", "index.js"), Published.Broken);
        var before = File.ReadAllText(Path.Combine(dir.Sub("home"), "toolchain.json"));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Updater().RollbackAsync(Claude, CancellationToken.None));

        Assert.Contains("boom: the adapter cannot start", refused.Message);
        Assert.Equal(before, File.ReadAllText(Path.Combine(dir.Sub("home"), "toolchain.json")));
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
        await using var h = new Harness();
        var account = h.Accounts.Add(Claude, h.Home("a"));

        var (_, facts) = await h.Start(h.Request("hello", agent: Claude, account: account));
        var ended = (Ended)(await facts.ThroughEnd()).Last();

        Assert.Equal(EndKind.Fatal, ended.Kind);
        Assert.Contains("agent update claude-code", ended.Raw);
    }
}
