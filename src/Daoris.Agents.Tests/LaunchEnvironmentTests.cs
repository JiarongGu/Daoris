using Daoris.Kernel;
using Xunit;

namespace Daoris.Agents.Tests;

public class LaunchEnvironmentTests : IDisposable
{
    readonly Scratch dir = new();

    public void Dispose() => dir.Dispose();

    // What a host session might carry: its own sign-ins, keys, token and role choices, beside what any program needs.
    static readonly Dictionary<string, string> Inherited = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PATH"] = "C:\\tools", ["SystemRoot"] = "C:\\Windows",
        ["CLAUDE_CONFIG_DIR"] = "host-claude", ["CODEX_HOME"] = "host-codex", ["CLAUDE_CODE_OAUTH_TOKEN"] = "oauth",
        ["ANTHROPIC_API_KEY"] = "sk-a", ["OPENAI_API_KEY"] = "sk-o", ["DAORIS_API_KEY"] = "sk-d", ["DAORIS_HOST_TOKEN"] = "token",
        ["ANTHROPIC_MODEL"] = "host-model", ["ENABLE_TOOL_SEARCH"] = "true",
    };

    ProcessSpec Prepare(AgentId agent, string? cli = null, ApiEndpoint? endpoint = null) =>
        LaunchEnvironment.Prepare(AgentAdapter.For(agent)!, new LaunchInput(dir.Sub("home"), dir.Path, Inherited, cli, endpoint));

    [Theory]
    [InlineData("claude-code")]
    [InlineData("codex-acp")]
    [InlineData("openai-compatible")]
    public void Every_launch_is_complete_drops_other_credentials_keys_and_the_host_s_own_variables_and_keeps_the_rest(string agent)
    {
        var spec = Prepare(new AgentId(agent));
        Assert.True(spec.ClearInherited);
        foreach (var gone in new[] { "CLAUDE_CODE_OAUTH_TOKEN", "ANTHROPIC_API_KEY", "OPENAI_API_KEY", "DAORIS_API_KEY", "DAORIS_HOST_TOKEN", "ANTHROPIC_MODEL" })
            Assert.False(spec.Environment.ContainsKey(gone), gone);
        Assert.Equal("C:\\tools", spec.Environment["PATH"]);
        Assert.NotEqual("host-claude", spec.Environment.GetValueOrDefault("CLAUDE_CONFIG_DIR"));
        Assert.NotEqual("host-codex", spec.Environment.GetValueOrDefault("CODEX_HOME"));
        Assert.True(Directory.Exists(dir.Sub("home")));   // the home is created before the start
    }

    // What a Claude Code or Codex session sets for its own children (its flag, entry point, port, thread and a base URL it was pointed at) is on no list here,
    // so a name is not kept for being missing from one: every variable named for those agents or their makers is left behind.
    [Theory]
    [InlineData("claude-code")]
    [InlineData("codex-acp")]
    public void A_launch_inherits_no_variable_named_for_the_agents_or_their_makers_whatever_its_name(string agent)
    {
        var inherited = new Dictionary<string, string>(Inherited, StringComparer.OrdinalIgnoreCase)
        {
            ["CLAUDECODE"] = "1", ["CLAUDE_CODE_ENTRYPOINT"] = "cli", ["CLAUDE_CODE_SSE_PORT"] = "5000", ["ANTHROPIC_BASE_URL"] = "https://proxy.test",
            ["CODEX_THREAD_ID"] = "t", ["CODEX_SANDBOX"] = "seatbelt", ["OPENAI_BASE_URL"] = "https://proxy.test", ["DEEPSEEK_BASE_URL"] = "https://x.test",
            ["GEMINI_API_KEY"] = "AIza-owner", ["GEMINI_SYSTEM_MD"] = "true", ["GOOGLE_API_KEY"] = "AIza-owner", ["GOOGLE_CLOUD_PROJECT"] = "p",
        };
        var spec = LaunchEnvironment.Prepare(AgentAdapter.For(new AgentId(agent))!, new LaunchInput(dir.Sub("home"), dir.Path, inherited));
        string[] makers = ["CLAUDE", "ANTHROPIC", "CODEX", "OPENAI", "DEEPSEEK", "GEMINI", "GOOGLE"];
        var named = spec.Environment.Keys.Where(k => makers.Any(m => k.StartsWith(m, StringComparison.OrdinalIgnoreCase))).Order();
        Assert.Equal(agent == "claude-code" ? ["CLAUDE_CONFIG_DIR"] : ["CODEX_HOME"], named);   // only the account's home, which the adapter itself sets
        Assert.Equal("C:\\tools", spec.Environment["PATH"]);
    }

    [Fact]
    public void A_run_given_who_commits_names_it_to_git_so_a_commit_in_the_agents_own_shell_is_by_the_repository_never_the_machines_global_identity()
    {
        var env = LaunchEnvironment.Prepare(AgentAdapter.For(AgentId.ClaudeCode)!, new LaunchInput(dir.Sub("home"), dir.Path, Inherited, CommitAs: ("Inkwell Root", "root@example.invalid"))).Environment;
        Assert.Equal(["Inkwell Root", "root@example.invalid", "Inkwell Root", "root@example.invalid"], new[] { "GIT_AUTHOR_NAME", "GIT_AUTHOR_EMAIL", "GIT_COMMITTER_NAME", "GIT_COMMITTER_EMAIL" }.Select(v => env[v]));
        Assert.False(Prepare(AgentId.ClaudeCode).Environment.ContainsKey("GIT_AUTHOR_NAME"));   // a run given none (the assistant's) names nobody
    }

    [Fact]
    public void Claude_runs_as_its_acp_adapter_with_its_home_and_switches_and_its_cli_and_codex_gets_only_its_home()
    {
        var claude = Prepare(AgentId.ClaudeCode, cli: "C:\\npm\\claude.exe");
        Assert.Equal("claude-code-acp", claude.Program);
        Assert.Equal(dir.Sub("home"), claude.Environment["CLAUDE_CONFIG_DIR"]);
        Assert.Equal("C:\\npm\\claude.exe", claude.Environment["CLAUDE_CODE_EXECUTABLE"]);
        Assert.Equal(("1", "1", "false"), (claude.Environment["DISABLE_UPDATES"], claude.Environment["DISABLE_AUTOUPDATER"], claude.Environment["ENABLE_TOOL_SEARCH"]));

        var codex = Prepare(AgentId.CodexAcp).Environment;
        Assert.Equal(dir.Sub("home"), codex["CODEX_HOME"]);
        Assert.DoesNotContain(codex.Keys, k => k is "CLAUDE_CONFIG_DIR" or "DISABLE_UPDATES" or "ENABLE_TOOL_SEARCH");
    }

    // Codex's Windows sandbox runs a command under a token that does not own the copy, and git refuses a repository whose owner is not the caller ("dubious ownership"). The launch names the copy
    // and the repository it is a worktree of safe, each by its exact path, in git's own variables after any the host had: never a wildcard, never a file. Where no sandbox runs under another
    // token, and for an agent with no such sandbox, nothing is added.
    [Fact]
    public void A_codex_launch_names_its_copy_and_main_repository_safe_to_git_by_exact_path_where_its_sandbox_runs_under_another_token()
    {
        var main = dir.Sub("main");
        var entry = Directory.CreateDirectory(Path.Combine(main, ".git", "worktrees", "k-1")).FullName;
        File.WriteAllText(Path.Combine(entry, "commondir"), "../..\n");
        var copy = Directory.CreateDirectory(dir.Sub("k-1")).FullName;
        File.WriteAllText(Path.Combine(copy, ".git"), $"gitdir: {entry}\n");
        var inherited = new Dictionary<string, string>(Inherited, StringComparer.OrdinalIgnoreCase) { ["GIT_CONFIG_COUNT"] = "1", ["GIT_CONFIG_KEY_0"] = "core.longpaths", ["GIT_CONFIG_VALUE_0"] = "true" };
        var inside = Directory.CreateDirectory(Path.Combine(copy, "src", "deep")).FullName;   // a session started in a folder inside the copy names the copy's top
        IReadOnlyDictionary<string, string?> Launched(AgentId agent) => LaunchEnvironment.Prepare(AgentAdapter.For(agent)!, new LaunchInput(dir.Sub("home"), inside, inherited)).Environment;

        var codex = Launched(AgentId.CodexAcp);
        string[] safe = OperatingSystem.IsWindows() ? [copy.Replace('\\', '/'), main.Replace('\\', '/')] : [];
        Assert.Equal((1 + safe.Length).ToString(), codex["GIT_CONFIG_COUNT"]);
        Assert.Equal(("core.longpaths", "true"), (codex["GIT_CONFIG_KEY_0"], codex["GIT_CONFIG_VALUE_0"]));
        Assert.Equal(safe.Select(p => ("safe.directory", (string?)p)), Enumerable.Range(1, safe.Length).Select(i => (codex[$"GIT_CONFIG_KEY_{i}"]!, codex[$"GIT_CONFIG_VALUE_{i}"])));
        Assert.Equal("1", Launched(AgentId.ClaudeCode)["GIT_CONFIG_COUNT"]);
    }

    [Fact]
    public void An_openai_compatible_account_is_given_its_base_url_model_and_key_each_in_its_own_variable_and_none_without_them()
    {
        var env = Prepare(AgentId.OpenAiCompatible, endpoint: new ApiEndpoint("https://api.example/v1", "chat-1", "sk-account")).Environment;
        Assert.Equal(("https://api.example/v1", "chat-1", "sk-account"), (env["DAORIS_API_BASE_URL"], env["DAORIS_API_MODEL"], env["DAORIS_API_KEY"]));
        Assert.DoesNotContain("sk-account", env.Where(e => e.Key != "DAORIS_API_KEY").Select(e => e.Value));
        Assert.DoesNotContain("sk-account", new ApiEndpoint("u", "m", "sk-account").ToString());
        Assert.DoesNotContain(Prepare(AgentId.OpenAiCompatible).Environment.Keys, k => k.StartsWith("DAORIS_API", StringComparison.Ordinal));
        Assert.DoesNotContain(Prepare(AgentId.CodexAcp, endpoint: new ApiEndpoint("u", "m", "k")).Environment.Keys, k => k.StartsWith("DAORIS_API", StringComparison.Ordinal));
    }

    [Fact]
    public void An_agent_s_usage_command_runs_in_the_same_environment_and_claude_s_runs_its_configured_cli_where_one_is_set()
    {
        var claude = AgentAdapter.For(AgentId.ClaudeCode)!;
        var input = new LaunchInput(dir.Sub("home"), dir.Path, Inherited);
        Assert.Equal("claude", LaunchEnvironment.Prepare(claude, input, claude.Usage!.Command).Program);

        var set = input with { Cli = "C:\\npm\\claude.exe", Program = "C:\\tools\\acp.js" };
        var usage = LaunchEnvironment.Prepare(claude, set, claude.Usage!.Command);
        Assert.Equal("C:\\npm\\claude.exe", usage.Program);
        Assert.Equal(dir.Sub("home"), usage.Environment["CLAUDE_CONFIG_DIR"]);
        Assert.False(usage.Environment.ContainsKey("DAORIS_HOST_TOKEN"));
        Assert.Equal("C:\\tools\\acp.js", LaunchEnvironment.Prepare(claude, set).Program);
    }

    [Fact]
    public void Codex_s_usage_command_runs_the_cli_its_install_holds_in_place_of_a_bare_name_on_the_path()
    {
        var codex = AgentAdapter.For(AgentId.CodexAcp)!;
        var input = new LaunchInput(dir.Sub("home"), dir.Path, Inherited);
        Assert.Equal("codex", LaunchEnvironment.Prepare(codex, input, codex.Usage!.Command).Program);

        var usage = LaunchEnvironment.Prepare(codex, input with { Cli = "C:\\install\\codex.js" }, codex.Usage!.Command);

        Assert.Equal("C:\\install\\codex.js", usage.Program);
        Assert.Equal(["app-server"], usage.Arguments);
        Assert.False(usage.Environment.ContainsKey("CLAUDE_CODE_EXECUTABLE"));
    }

    // An npm install leaves, in its .bin folder, a shell script named for the program and a .cmd beside it: the script cannot be started on
    // Windows, the .cmd is what resolves to node and the program's own script.
    // Claude's program is configured as the path its own installer names (no extension); the file on Windows is that name with .exe.
    [Fact]
    public void A_configured_program_named_without_its_extension_is_started_as_the_exe_beside_it_where_there_is_one()
    {
        var program = Path.Combine(dir.Sub("bin"), "claude");
        Directory.CreateDirectory(dir.Sub("bin"));
        File.WriteAllText(program + ".exe", "");
        var claude = AgentAdapter.For(AgentId.ClaudeCode)!;
        var input = new LaunchInput(dir.Sub("home"), dir.Path, Inherited, Cli: program);

        var usage = LaunchEnvironment.Prepare(claude, input, claude.Usage!.Command).Program;

        Assert.Equal(OperatingSystem.IsWindows() ? program + ".exe" : program, usage);
    }

    [Fact]
    public void An_npm_program_named_without_its_extension_is_started_as_the_cmd_shim_beside_it_where_there_is_one()
    {
        var bin = dir.Sub("bin");
        Directory.CreateDirectory(bin);
        var script = Path.Combine(bin, "agent");
        File.WriteAllText(script, "#!/bin/sh\n");
        File.WriteAllText(script + ".cmd", "@ECHO off\r\n");
        var input = new LaunchInput(dir.Sub("home"), dir.Path, Inherited, Program: script);

        var program = LaunchEnvironment.Prepare(AgentAdapter.For(AgentId.CodexAcp)!, input).Program;

        Assert.Equal(OperatingSystem.IsWindows() ? script + ".cmd" : script, program);
    }

}
