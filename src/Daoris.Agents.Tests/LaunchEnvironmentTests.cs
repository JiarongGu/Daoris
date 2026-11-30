using Daoris.Kernel;
using Xunit;

namespace Daoris.Agents.Tests;

public class LaunchEnvironmentTests : IDisposable
{
    static readonly TimeSpan Guard = TimeSpan.FromSeconds(30);

    readonly Scratch dir = new();

    public void Dispose() => dir.Dispose();

    // What a host session might carry: its own sign-ins, keys, token and role choices, beside what any program needs.
    static readonly Dictionary<string, string> Inherited = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PATH"] = "C:\\tools", ["SystemRoot"] = "C:\\Windows", ["USERPROFILE"] = "C:\\home\\x",
        ["CLAUDE_CONFIG_DIR"] = "host-claude", ["CODEX_HOME"] = "host-codex", ["CLAUDE_CODE_OAUTH_TOKEN"] = "oauth",
        ["ANTHROPIC_API_KEY"] = "sk-a", ["OPENAI_API_KEY"] = "sk-o", ["DSH_API_KEY"] = "sk-d", ["DAORIS_HOST_TOKEN"] = "token",
        ["DAORIS_SESSION"] = "s1", ["ANTHROPIC_MODEL"] = "host-model", ["ENABLE_TOOL_SEARCH"] = "true",
    };

    ProcessSpec Prepare(AgentId agent, string? cli = null, string? key = null) =>
        LaunchEnvironment.Prepare(AgentAdapter.For(agent)!, new LaunchInput(dir.Sub("home"), dir.Path, Inherited, cli, key));

    [Theory]
    [InlineData("claude-code")]
    [InlineData("codex-acp")]
    [InlineData("dsh")]
    public void Every_launch_drops_other_credentials_keys_and_the_host_s_own_variables_and_keeps_the_rest(string agent)
    {
        var env = Prepare(new AgentId(agent)).Environment;
        foreach (var gone in new[] { "CLAUDE_CODE_OAUTH_TOKEN", "ANTHROPIC_API_KEY", "OPENAI_API_KEY", "DAORIS_HOST_TOKEN", "DAORIS_SESSION", "ANTHROPIC_MODEL" })
            Assert.False(env.ContainsKey(gone), gone);
        Assert.False(env.ContainsKey("DSH_API_KEY"));
        Assert.Equal("C:\\tools", env["PATH"]);
        Assert.Equal("C:\\Windows", env["SystemRoot"]);
        Assert.NotEqual("host-claude", env.GetValueOrDefault("CLAUDE_CONFIG_DIR"));
        Assert.NotEqual("host-codex", env.GetValueOrDefault("CODEX_HOME"));
    }

    [Fact]
    public void The_environment_is_complete_so_nothing_else_is_inherited()
    {
        Assert.True(Prepare(AgentId.ClaudeCode).ClearInherited);
    }

    [Fact]
    public void Claude_runs_as_its_acp_adapter_with_its_home_and_switches_and_is_told_its_cli()
    {
        var spec = Prepare(AgentId.ClaudeCode, cli: "C:\\npm\\claude.exe");
        var env = spec.Environment;
        Assert.Equal("claude-code-acp", spec.Program);
        Assert.Empty(spec.Arguments);
        Assert.Null(spec.Stdin);
        Assert.Equal("C:\\npm\\claude.exe", env["CLAUDE_CODE_EXECUTABLE"]);
        Assert.Equal(dir.Sub("home"), env["CLAUDE_CONFIG_DIR"]);
        Assert.Equal("1", env["DISABLE_UPDATES"]);
        Assert.Equal("1", env["DISABLE_AUTOUPDATER"]);
        Assert.Equal("false", env["ENABLE_TOOL_SEARCH"]);
        // model and effort go by the protocol, never by the environment
        Assert.False(env.ContainsKey("ANTHROPIC_MODEL"));
        Assert.False(env.ContainsKey("CLAUDE_CODE_EFFORT_LEVEL"));
    }

    [Fact]
    public void Claude_s_status_and_usage_commands_run_its_cli_which_is_the_configured_executable_where_one_is_set()
    {
        var claude = AgentAdapter.For(AgentId.ClaudeCode)!;
        var input = new LaunchInput(dir.Sub("home"), dir.Path, Inherited);
        Assert.Equal("claude", LaunchEnvironment.Prepare(claude, input, claude.Status!).Program);
        Assert.Equal("claude", LaunchEnvironment.Prepare(claude, input, claude.Usage!.Command).Program);

        var set = input with { ClaudeExecutable = "C:\\npm\\claude.exe", Program = "C:\\tools\\acp.js" };
        var status = LaunchEnvironment.Prepare(claude, set, claude.Status!);
        var usage = LaunchEnvironment.Prepare(claude, set, claude.Usage!.Command);
        Assert.Equal("C:\\npm\\claude.exe", status.Program);
        Assert.Equal(["auth", "status"], status.Arguments);
        Assert.Equal("C:\\npm\\claude.exe", usage.Program);
        Assert.Contains("--input-format", usage.Arguments);
        Assert.Null(usage.Stdin);
        Assert.Equal("C:\\tools\\acp.js", LaunchEnvironment.Prepare(claude, set).Program);
    }

    [Fact]
    public void Codex_gets_only_its_home_and_none_of_claude_s_switches()
    {
        var env = Prepare(AgentId.CodexAcp).Environment;
        Assert.Equal(dir.Sub("home"), env["CODEX_HOME"]);
        Assert.False(env.ContainsKey("CLAUDE_CONFIG_DIR"));
        Assert.False(env.ContainsKey("DISABLE_UPDATES"));
        Assert.False(env.ContainsKey("ENABLE_TOOL_SEARCH"));
    }

    [Fact]
    public void Dsh_is_given_its_key_only_when_the_account_holds_one()
    {
        Assert.False(Prepare(AgentId.Dsh).Environment.ContainsKey("DSH_API_KEY"));
        Assert.Equal("sk-account", Prepare(AgentId.Dsh, key: "sk-account").Environment["DSH_API_KEY"]);
        Assert.Equal(["acp"], Prepare(AgentId.Dsh).Arguments);
        Assert.False(Prepare(AgentId.CodexAcp, key: "sk-account").Environment.ContainsKey("DSH_API_KEY"));
    }

    [Fact]
    public void An_agent_s_own_command_runs_in_the_same_environment_and_takes_a_program_override_only_for_its_own_program()
    {
        var adapter = TestAgents.All.First(a => a.Id == TestAgents.Stub);
        var input = new LaunchInput(dir.Sub("home"), dir.Path, Inherited, Program: "C:\\tools\\stub.exe");
        var status = LaunchEnvironment.Prepare(adapter, input, adapter.Status!);
        Assert.Equal("C:\\tools\\stub.exe", status.Program);
        Assert.Equal(["status"], status.Arguments);
        Assert.Equal(dir.Sub("home"), status.Environment["DAORIS_STUB_HOME"]);
        Assert.False(status.Environment.ContainsKey("DAORIS_HOST_TOKEN"));

        var claude = AgentAdapter.For(AgentId.ClaudeCode)!;
        var other = LaunchEnvironment.Prepare(claude, input with { Program = "C:\\tools\\fake.js", ClaudeExecutable = "C:\\npm\\claude.exe" }, new Command("git", ["status"]));
        Assert.Equal("git", other.Program);
        Assert.Null(other.Stdin);
    }

    [Fact]
    public void The_home_is_created_before_the_start()
    {
        Assert.False(Directory.Exists(dir.Sub("home")));
        Prepare(AgentId.CodexAcp);
        Assert.True(Directory.Exists(dir.Sub("home")));
    }

    [Fact]
    public async Task An_npm_installed_agent_starts_as_node_plus_its_script_with_the_prepared_environment()
    {
        var bin = dir.Sub("npm-bin");
        Directory.CreateDirectory(Path.Combine(bin, "node_modules", "codex-acp"));
        File.WriteAllText(Path.Combine(bin, "node_modules", "codex-acp", "cli.js"),
            "console.log(process.env.CODEX_HOME+'|'+String(process.env.OPENAI_API_KEY))");
        File.WriteAllText(Path.Combine(bin, "codex-acp.cmd"),
            "@ECHO off\r\n\"%_prog%\"  \"%dp0%\\node_modules\\codex-acp\\cli.js\" %*\r\n");
        var inherited = new Dictionary<string, string>(Inherited)
        {
            ["PATH"] = bin + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH"),
            ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot")!,
        };
        var spec = LaunchEnvironment.Prepare(AgentAdapter.For(AgentId.CodexAcp)!, new LaunchInput(dir.Sub("home"), dir.Path, inherited));

        await using var held = new HeldProcesses(dir.Sub("records"), new FakeClock()).Start(spec, "tests");
        using var cts = new CancellationTokenSource(Guard);
        await using var lines = held.Lines.GetAsyncEnumerator(cts.Token);
        Assert.True(await lines.MoveNextAsync());
        Assert.Equal($"{dir.Sub("home")}|undefined", lines.Current);
    }
}
