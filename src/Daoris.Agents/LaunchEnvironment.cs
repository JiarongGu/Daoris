using Daoris.Kernel;

namespace Daoris.Agents;

internal sealed record LaunchInput(string Home, string WorkingDirectory, IReadOnlyDictionary<string, string> Inherited,
    string? ClaudeExecutable = null, string? ApiKey = null, string? Program = null);

/// <summary>The one place a launch is worked out: what a started agent inherits, what it is given, where it is created. A session
/// never inherits another agent's credentials or home, a pay-per-use key, or the host's own variables.</summary>
internal static class LaunchEnvironment
{
    public const string DshKey = "DSH_API_KEY";
    public const string HostTokenPrefix = "DAORIS_";

    static readonly string[] Dropped =
    [
        // every agent's home and sign-in credential
        "CLAUDE_CONFIG_DIR", "CLAUDE_CODE_OAUTH_TOKEN", "CODEX_HOME",
        // pay-per-use keys, by name
        "ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN", "OPENAI_API_KEY", "CODEX_API_KEY", DshKey, "DEEPSEEK_API_KEY",
        // what a parent session chose for itself
        "ANTHROPIC_MODEL", "CLAUDE_CODE_EFFORT_LEVEL", "CLAUDE_CODE_EXECUTABLE", "DISABLE_UPDATES", "DISABLE_AUTOUPDATER", "ENABLE_TOOL_SEARCH",
    ];

    /// <summary>Creates the account's home, then returns the spec to start. The environment is complete (ClearInherited), so what the
    /// host inherited reaches the agent only where this function lets it.</summary>
    public static ProcessSpec Prepare(AgentAdapter adapter, LaunchInput input)
    {
        Directory.CreateDirectory(input.Home);

        var environment = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in input.Inherited)
        {
            if (name.StartsWith(HostTokenPrefix, StringComparison.OrdinalIgnoreCase)
                || Dropped.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
            environment[name] = value;
        }
        if (adapter.HomeVariable is { } home) environment[home] = input.Home;
        foreach (var (name, value) in adapter.Needs(input)) environment[name] = value;

        return new ProcessSpec(input.Program ?? adapter.Program, adapter.Arguments, input.WorkingDirectory, environment,
            ClearInherited: true, Stdin: null);
    }

    /// <summary>The same environment for one of the agent's other commands (its status, its usage read). Claude's own CLI is the
    /// configured executable where one is set.</summary>
    public static ProcessSpec Prepare(AgentAdapter adapter, LaunchInput input, Command command) =>
        Prepare(adapter, input) with
        {
            Program = command.Program == adapter.Program ? input.Program ?? command.Program
                : command.Program == ClaudeAdapter.Cli && input.ClaudeExecutable is { } cli ? cli : command.Program,
            Arguments = command.Arguments,
        };
}
