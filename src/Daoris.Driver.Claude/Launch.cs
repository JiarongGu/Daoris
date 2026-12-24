using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Driver.Claude;

public sealed record Launch(string Program, ImmutableArray<string> Arguments, string Folder, ImmutableDictionary<string, string> Environment,
    string SessionId, ImmutableSortedDictionary<string, RunDoor> Doors)
{
    public const string GitBash = "CLAUDE_CODE_GIT_BASH_PATH";
    internal const string Home = "CLAUDE_CONFIG_DIR";

    /// <summary>A variable a setting may not give the program: the account's sign-in, or one of the program's own switches.</summary>
    internal static bool Decides(string name) => name.StartsWith("ANTHROPIC_", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("CLAUDE_", StringComparison.OrdinalIgnoreCase) || name.Equals("DISABLE_AUTO_COMPACT", StringComparison.OrdinalIgnoreCase);

    public static Launch For(RunStart start, string accountHome, ProgramEnvironment required, Carried? setup = null)
    {
        setup ??= Carried.Nothing;
        var env = required.Start(new Dictionary<string, string> { [Home] = accountHome }, start.Env);
        ArgumentException.ThrowIfNullOrWhiteSpace(env[Home]);
        env.Remove("CLAUDE_AUTO_BACKGROUND_TASKS");
        env["DISABLE_AUTO_COMPACT"] = "1";
        env["CLAUDE_CODE_DISABLE_BACKGROUND_TASKS"] = "1";
        env["CLAUDE_CODE_EXPERIMENTAL_AGENT_TEAMS"] = "0";
        env["CLAUDE_CODE_DISABLE_AGENT_VIEW"] = "1";
        env["CLAUDE_CODE_MCP_AUTO_BACKGROUND_MS"] = "0";
        env["CLAUDE_CODE_DISABLE_CRON"] = "1";
        env["CLAUDE_CODE_DISABLE_WORKFLOWS"] = "1";
        env["CLAUDE_CODE_RESUME_INTERRUPTED_TURN"] = "0";
        if (!setup.Folders.IsEmpty) env[Carried.Instructed] = "1";
        // Connectors belong to the account's sign-in, and are no part of a setup anyone chose here.
        if (setup.PluginServers) env["ENABLE_CLAUDEAI_MCP_SERVERS"] = "false";

        var session = start.Mark ?? Guid.NewGuid().ToString();
        string[] excluded = [.. Codec.TurnStarters, .. Codec.Unavailable, "Agent(isolation:worktree)"];
        // A skill can allow tools by itself. Where the role is asked about them, so is every server handed over.
        var asks = Codec.Own.Values.SelectMany(names => names).Concat(start.Own[ActClass.Other] == Cell.Ask
            ? setup.Servers.Select(name => "mcp__" + string.Concat(name.Select(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' ? c : '_'))) : []);
        var settings = (JsonObject)setup.Settings.DeepClone();
        Carried.Merge(settings, new()
        {
            ["permissions"] = new JsonObject { ["ask"] = JsonSerializer.SerializeToNode(asks) }, ["disableAllHooks"] = true, ["crossSessionInbound"] = "refuse",
        });
        const string server = """{"mcpServers":{"daoris":{"type":"sdk","name":"daoris"}}}""";
        return new("claude", ["-p", "--verbose", "--input-format", "stream-json", "--output-format", "stream-json",
            "--include-partial-messages", "--permission-mode", "manual", "--permission-prompt-tool", "stdio",
            "--setting-sources", "", .. setup.PluginServers ? Array.Empty<string>() : ["--strict-mcp-config"],
            // Of two servers of one name it keeps the last, so Daoris's own cannot be replaced.
            "--mcp-config", .. setup.ServerFiles, server, "--allowedTools", "mcp__daoris__*",
            .. setup.Folders.SelectMany(folder => new[] { "--add-dir", folder }), .. setup.Bundles.SelectMany(folder => new[] { "--plugin-dir", folder }),
            .. setup.Told is { } told ? new[] { "--append-system-prompt-file", told } : [],
            "--settings", settings.ToJsonString(), "--disallowedTools", string.Join(',', excluded),
            .. Offered(start),
            "--model", start.Cast.Model ?? throw new ArgumentException("the cast needs a model"),
            .. start.Cast.Effort is { } effort ? new[] { "--effort", effort } : [],
            start.Mark is null ? "--session-id" : "--resume", session], start.Folder, env.ToImmutableDictionary(required.Comparer), session, start.Doors);
    }

    /// <summary>The own tools to offer. A class refused is left out. A tool this driver does not know cannot be told to ask, so the known ones are named
    /// wherever a class is not simply allowed, and none is named where all are.</summary>
    static string[] Offered(RunStart start) => !start.ReadOnly && OwnRules.Classes.All(start.Allows) ? []
        : ["--tools", string.Join(',', Codec.Own.Where(own => start.Own[own.Key] != Cell.Refused && (!start.ReadOnly || own.Key == ActClass.Read))
            .SelectMany(own => own.Value))];

    public string Transcript => $"{TranscriptFolder(Environment[Home], Folder)}/{SessionId}.jsonl";

    public static string TranscriptFolder(string home, string folder) => $"{home.TrimEnd('/')}/projects/{Project(folder)}";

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
