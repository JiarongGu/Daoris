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

    public const string AccountHome = "CODEX_HOME";
    internal JsonElement Approvals => Start.ReadOnly ? JsonSerializer.SerializeToElement("never") : Policy;

    public static Card Describe(ImmutableArray<Model> models) => new("codex")
    {
        Models = models, AcceptsNamedModels = models.IsEmpty, ReportsFullTier = true, Seeding = Seeding.Plain, Resumes = true, MidTurn = true,
        LaunchVariables = [AccountHome, "PATH"], ReadOnly = true, Family = "GPT",
        Catches = Enum.GetValues<ActClass>().ToImmutableDictionary(c => c, c => c == ActClass.Door ? Catch.Decided : Catch.Seen)
    };

    public static Launch For(RunStart start, IReadOnlyDictionary<string, string> required)
    {
        var env = ImmutableDictionary.CreateBuilder<string, string>(StringComparer.OrdinalIgnoreCase);
        env.AddRange(required);
        env.Remove(AccountHome);
        foreach (var pair in start.Env) env[pair.Key] = pair.Value;
        ArgumentException.ThrowIfNullOrWhiteSpace(env.GetValueOrDefault(AccountHome));
        ArgumentException.ThrowIfNullOrWhiteSpace(start.Cast.Model);
        string[] settings = ["project_doc_max_bytes=0", "history.persistence=\"none\"", "hooks.PermissionRequest=[]",
            "hooks.PreToolUse=[]", "tools.experimental_request_user_input.enabled=false", .. Disabled.Select(f => $"features.{f}=false")];
        var launch = new Launch("codex", ["app-server", "--strict-config", .. settings.SelectMany(s => new[] { "-c", s })],
            start.Folder, env.ToImmutable(), start);
        if (start.Mark is not { } mark) return launch;
        // The effective sandbox is known only after config/read. Reject a different offer before starting a tree.
        var last = mark.LastIndexOf(':');
        var split = last > 0 ? mark.LastIndexOf(':', last - 1) : -1;
        if (split <= 0 || string.IsNullOrWhiteSpace(mark[..split])) throw new MarkRefusedException();
        var thread = mark[..split];
        var sandbox = mark[(split + 1)..last];
        if (mark != launch.Mark(thread, sandbox)) throw new MarkRefusedException();
        return launch with { ResumeThread = thread, ExpectedSandbox = sandbox };
    }

    internal string? ResumeThread { get; private init; }
    internal string? ExpectedSandbox { get; private init; }
    internal string ThreadMethod => ResumeThread == null ? "thread/start" : "thread/resume";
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
            Program, Arguments, environment = Environment.OrderBy(p => p.Key, StringComparer.Ordinal), sandbox = sandbox ?? "",
            offered = Start.Doors.Select(d => new { d.Key, d.Value.Kind }), thread = ThreadSettings()
        });
        return $"{thread}:{sandbox}:{Convert.ToHexStringLower(SHA256.HashData(settings))}";
    }

    internal object ThreadSettings(string? thread = null)
    {
        var settings = new Dictionary<string, object?>
        {
            ["cwd"] = Folder, ["model"] = Start.Cast.Model, ["sandbox"] = "read-only",
            ["approvalsReviewer"] = "user", ["approvalPolicy"] = Approvals,
            ["config"] = Start.Cast.Effort is { } effort ? new { model_reasoning_effort = effort } : null
        };
        if (thread != null) settings["threadId"] = thread;
        else settings["dynamicTools"] = Doors.Select(d =>
        {
            var door = Start.Doors[d.Value];
            return new { type = "function", name = d.Key, description = door.Description, inputSchema = door.InputSchema };
        });
        return settings;
    }
}
