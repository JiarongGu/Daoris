using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

public sealed record Launch(string Program, ImmutableArray<string> Arguments, string Folder, ImmutableDictionary<string, string> Environment,
    string SessionId, ImmutableSortedDictionary<string, RunDoor> Doors)
{
    const string Home = "CLAUDE_CONFIG_DIR";
    internal ImmutableArray<string> Excluded { get; private init; }

    public static Launch For(RunStart start, string accountHome, IReadOnlyDictionary<string, string> required, bool capture = false)
    {
        var env = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.OrdinalIgnoreCase);
        env.AddRange(required);
        env[Home] = accountHome;
        foreach (var pair in start.Env) env[pair.Key] = pair.Value;
        ArgumentException.ThrowIfNullOrWhiteSpace(env[Home]);
        env.Remove("CLAUDE_AUTO_BACKGROUND_TASKS");
        env["CLAUDE_CODE_DISABLE_BACKGROUND_TASKS"] = "1";
        env["CLAUDE_CODE_EXPERIMENTAL_AGENT_TEAMS"] = "0";
        env["CLAUDE_CODE_DISABLE_AGENT_VIEW"] = "1";
        env["CLAUDE_CODE_MCP_AUTO_BACKGROUND_MS"] = "0";
        env["CLAUDE_CODE_DISABLE_CRON"] = "1";
        env["CLAUDE_CODE_DISABLE_WORKFLOWS"] = "1";
        env["CLAUDE_CODE_RESUME_INTERRUPTED_TURN"] = "0";

        var session = start.Mark ?? Guid.NewGuid().ToString();
        ImmutableArray<string> excluded = [.. Codec.TurnStarters, .. Codec.Outside, "Agent(isolation:worktree)",
            .. Codec.Fetches, .. capture ? [] : Codec.Executions];
        var settings = JsonSerializer.Serialize(new
        {
            permissions = new { ask = capture ? Codec.Writes.AddRange(Codec.Executions) : Codec.Writes, blockReadsOutsideWorkingDirectories = true },
            disableAllHooks = true, crossSessionInbound = "refuse"
        });
        const string server = """{"mcpServers":{"daoris":{"type":"sdk","name":"daoris"}}}""";
        return new("claude", ["-p", "--verbose", "--input-format", "stream-json", "--output-format", "stream-json",
            "--include-partial-messages", "--permission-mode", "manual", "--permission-prompt-tool", "stdio",
            "--setting-sources", "", "--strict-mcp-config", "--mcp-config", server, "--allowedTools", "mcp__daoris__*",
            "--settings", settings, "--disallowedTools", string.Join(',', excluded),
            "--model", start.Cast.Model ?? throw new ArgumentException("the cast needs a model"),
            .. start.Cast.Effort is { } effort ? new[] { "--effort", effort } : [],
            start.Mark is null ? "--session-id" : "--resume", session], start.Folder, env.ToImmutable(), session, start.Doors)
            { Excluded = excluded };
    }

    public string Transcript => $"{Environment[Home].TrimEnd('/')}/projects/{Project(Folder)}/{SessionId}.jsonl";

    static string Project(string folder)
    {
        var name = new string([.. folder.EnumerateRunes().Select(c => c.IsAscii && Rune.IsLetterOrDigit(c) ? (char)c.Value : '-')]);
        if (name.Length <= 200) return name;
        long hash = Math.Abs((long)folder.EnumerateRunes().Aggregate(0, (n, c) => unchecked(n * 31 + c.Value)));
        const string digits = "0123456789abcdefghijklmnopqrstuvwxyz";
        var suffix = "";
        do
        {
            suffix = digits[(int)(hash % 36)] + suffix;
            hash /= 36;
        } while (hash != 0);
        return name[..200] + "-" + suffix;
    }
}
