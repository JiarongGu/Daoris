using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using Daoris.Runtime;

namespace Daoris.Driver.Codex;

public sealed record Launch(string Program, ImmutableArray<string> Arguments, string Folder, ImmutableDictionary<string, string> Environment,
    RunStart Start)
{
    internal static readonly string[] Disabled = ["hooks", "guardian_approval", "memories", "plugins", "apps", "goals",
        "multi_agent", "multi_agent_v2", "multi_agent_v2_dynamic_tools", "default_mode_request_user_input"];

    internal static readonly JsonElement Policy = JsonSerializer.SerializeToElement(new
    {
        granular = new { sandbox_approval = true, rules = true, request_permissions = false, mcp_elicitations = false, skill_approval = false }
    });

    public static Card Describe(ImmutableArray<Model> models) => new("codex")
    {
        Models = models, Seeding = Seeding.Plain,
        Catches = Enum.GetValues<ActClass>().ToImmutableDictionary(c => c, c => c == ActClass.Door ? Catch.Decided : Catch.Seen)
    };

    public static Launch For(RunStart start, IReadOnlyDictionary<string, string> required)
    {
        var env = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.OrdinalIgnoreCase);
        env.AddRange(required);
        env.Remove("CODEX_HOME");
        foreach (var pair in start.Env) env[pair.Key] = pair.Value;
        ArgumentException.ThrowIfNullOrWhiteSpace(env.GetValueOrDefault("CODEX_HOME"));
        ArgumentException.ThrowIfNullOrWhiteSpace(start.Cast.Model);
        string[] settings = ["project_doc_max_bytes=0", "history.persistence=\"none\"", "hooks.PermissionRequest=[]",
            "hooks.PreToolUse=[]", "tools.experimental_request_user_input.enabled=false", .. Disabled.Select(f => $"features.{f}=false")];
        return new("codex", ["app-server", "--strict-config", .. settings.SelectMany(s => new[] { "-c", s })],
            start.Folder, env.ToImmutable(), start);
    }

    internal ImmutableSortedDictionary<string, string> Doors { get; } = WireNames(Start);

    // Keep names used in the brief (ask, hand_back). Allocate aliases outside the entire offered set.
    static ImmutableSortedDictionary<string, string> WireNames(RunStart start)
    {
        var names = ImmutableSortedDictionary.CreateBuilder<string, string>(StringComparer.Ordinal);
        var alias = 0;
        foreach (var name in start.Doors.Keys)
        {
            var wire = name;
            if (name.Length is 0 or > 64 || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-')))
                do { wire = $"daoris_{alias++}"; } while (start.Doors.ContainsKey(wire));
            names.Add(wire, name);
        }
        return names.ToImmutable();
    }

    internal string Mark(string thread, string? sandbox)
    {
        var settings = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Program, Arguments, environment = Environment.OrderBy(p => p.Key, StringComparer.Ordinal), sandbox,
            offered = Start.Doors.Select(d => new { d.Key, d.Value.Kind }), thread = ThreadSettings()
        });
        return $"{thread}:{Convert.ToHexStringLower(SHA256.HashData(settings))}";
    }

    internal object ThreadSettings() => new
    {
        cwd = Folder, model = Start.Cast.Model, sandbox = "read-only", approvalsReviewer = "user", approvalPolicy = Policy,
        config = Start.Cast.Effort is { } effort ? new { model_reasoning_effort = effort } : null,
        dynamicTools = Doors.Select(d =>
        {
            var door = Start.Doors[d.Value];
            return new { type = "function", name = d.Key, description = door.Description, inputSchema = door.InputSchema };
        })
    };
}
