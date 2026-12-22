using System.Collections.Immutable;
using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Hal.Protocol;
using Daoris.Runtime;

namespace Daoris.Driver.Codex;

/// <summary>Read the effective config and every enabled source. The run supplies directory readings through Hal.</summary>
internal static class Home
{
    // Codex reports canonical paths. Bind both the launch and its resume mark to the folders actually selected.
    internal static async Task<RunStart> ResolveAsync(RunStart start, ProgramEnvironment system, IMachine machine, CancellationToken ct)
    {
        var home = ProgramEnvironment.Binding(start.Env, Launch.AccountHome, system.Comparer)
            ?? throw new ArgumentException("Missing account home.");
        ArgumentException.ThrowIfNullOrWhiteSpace(home.Value);
        return start with
        {
            Env = start.Env.SetItem(home.Key, await Resolve(home.Value).ConfigureAwait(false)),
            Folder = await Resolve(start.Folder).ConfigureAwait(false)
        };

        async Task<string> Resolve(string path)
        {
            var stat = await machine.StatAsync(path, ct).ConfigureAwait(false);
            if (stat.Fault is { } fault) throw new HalFault(fault, stat.Reason);
            return stat.Value?.Resolved ?? path;
        }
    }

    internal static string PathKey(string path)
    {
        var key = path.Replace('\\', '/').TrimEnd('/');
        if (key.StartsWith("//?/UNC/", StringComparison.OrdinalIgnoreCase)) return "//" + key[8..];
        return key.StartsWith("//?/", StringComparison.Ordinal) ? key[4..] : key;
    }

    internal static bool SameFolder(string actual, string expected, bool windows) => windows
        ? StringComparer.OrdinalIgnoreCase.Equals(PathKey(actual), PathKey(expected))
        : actual.TrimEnd('/') == expected.TrimEnd('/');

    internal static (string? Level, ImmutableArray<string> Folders) Inspect(Launch launch, JsonElement reply, bool windows)
    {
        var config = reply.GetProperty("config");
        Check(config);
        if (!reply.Has("layers")) throw new Broken("config layers unavailable");
        var names = windows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        string Key(string path) => windows ? PathKey(path) : path.TrimEnd('/');
        var folders = new HashSet<string>(names);
        var disabled = new HashSet<string>(names);
        foreach (var layer in reply.GetProperty("layers").EnumerateArray())
        {
            var source = layer.GetProperty("name");
            var enabled = !layer.Has("disabledReason");
            if (enabled) Check(layer.GetProperty("config"));
            switch (source.Name("type"))
            {
                case "sessionFlags": break;
                case "project":
                    (enabled ? folders : disabled).Add(Key(source.Name("dotCodexFolder")));
                    break;
                case "user" or "system" or "packagedDefaults" or "legacyManagedConfigTomlFromFile":
                    var file = Key(source.Name("file"));
                    var slash = file.LastIndexOf('/');
                    if (slash < 0) throw new JsonException();
                    if (enabled) folders.Add(file[..slash]);
                    break;
                default: throw new Broken("uncontrolled config layer");
            }
        }
        folders.Add(Key(launch.Environment[Launch.AccountHome]));
        var work = Key(launch.Folder) + "/.codex";
        if (!disabled.Contains(work)) folders.Add(work);
        return (windows ? WindowsSandbox(config) : null, [.. folders.Select(f => f + "/rules")]);
    }

    static string WindowsSandbox(JsonElement config)
    {
        var features = config.Field("features");
        var mode = config.Field("windows").Optional("sandbox") ??
            (features.Flag("elevated_windows_sandbox") ? "elevated" :
                features.Flag("experimental_windows_sandbox") || features.Flag("enable_experimental_windows_sandbox") ? "unelevated" : "disabled");
        if (mode is not ("elevated" or "unelevated" or "mxc" or "disabled")) throw new Broken("unknown Windows sandbox");
        return mode;
    }

    static void Check(JsonElement config)
    {
        if (config.ValueKind != JsonValueKind.Object) throw new JsonException();
        foreach (var pair in config.EnumerateObject())
        {
            if (pair.Value.ValueKind == JsonValueKind.Null) continue;
            if (pair.Name is "windows" or "features" or "tools" or "history" && pair.Value.ValueKind != JsonValueKind.Object)
                throw new JsonException();
            if (pair.Name is "instructions" or "developer_instructions" or "model_instructions_file" or "experimental_compact_prompt_file"
                or "compact_prompt" or "notify" or "profile" or "experimental_instructions_file"
                || pair.Name == "mcp_servers" && pair.Value.GetPropertyCount() != 0
                || pair.Name == "hooks" && pair.Value.EnumerateObject().Any(p => p.Value.GetArrayLength() != 0)
                || pair.Name == "features" && (Launch.Disabled.Any(f => pair.Value.Flag(f))
                    || pair.Value.Flag("codex_hooks") || pair.Value.Flag("plugin_hooks") || pair.Value.Flag("collab") || pair.Value.Flag("memory_tool"))
                || pair.Name == "project_doc_max_bytes" && pair.Value.GetInt64() != 0
                || pair.Name == "history" && pair.Value.Optional("persistence") is not (null or "none")
                || pair.Name == "tools" && pair.Value.Field("experimental_request_user_input").Flag("enabled"))
                throw new Broken($"uncontrolled config: {pair.Name}");
        }
    }

    // Accept comments and literal prompt/forbidden rules. Anything computed, implicit or unknown could allow execution.
    static readonly Regex Rules = new("""
        \A(?:\s+|\#[^\r\n]*|prefix_rule\s*\(\s*
          pattern\s*=\s*\[\s*(?:(?:'[^'\\\r\n]*'|"[^"\\\r\n]*")\s*,?\s*)+\]\s*,\s*
          decision\s*=\s*(?:'(?:prompt|forbidden)'|"(?:prompt|forbidden)")\s*,?\s*\)
        )*\z
        """, RegexOptions.NonBacktracking | RegexOptions.IgnorePatternWhitespace);

    internal static bool Clear(ImmutableArray<string> folders, IReadOnlyDictionary<string, string[]> files) =>
        folders.All(f => files.TryGetValue(f, out var contents) && contents.All(text => Rules.IsMatch(text)));
}
