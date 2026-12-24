using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;

namespace Daoris.Driver.Codex;

public sealed record Launch(string Program, ImmutableArray<string> Arguments, string Folder, ImmutableDictionary<string, string> Environment,
    RunStart Start)
{
    internal static readonly string[] Disabled = ["hooks", "guardian_approval", "memories", "plugins", "apps", "goals",
        "multi_agent", "multi_agent_v2", "multi_agent_v2_dynamic_tools", "default_mode_request_user_input"];

    /// <summary>The settings that leave a class of its own tools out of what Codex offers, given only where the role refuses that class.</summary>
    internal static readonly ImmutableSortedDictionary<ActClass, string[]> Without = ImmutableSortedDictionary.CreateRange(new Dictionary<ActClass, string[]>
    {
        [ActClass.Read] = ["tools.view_image=false"], [ActClass.Run] = ["features.shell_tool=false", "features.unified_exec=false"],
        [ActClass.Fetch] = ["web_search=\"disabled\""], [ActClass.Other] = ["features.image_generation=false"],
    });

    internal static readonly JsonElement Policy = JsonSerializer.SerializeToElement(new
    {
        granular = new { sandbox_approval = true, rules = true, request_permissions = false, mcp_elicitations = false, skill_approval = false }
    });

    public const string AccountHome = "CODEX_HOME";
    internal JsonElement Approvals => Start.ReadOnly ? JsonSerializer.SerializeToElement("never") : Policy;

    /// <summary>The project's own instructions are read, by Codex itself.</summary>
    internal bool Docs => Start.Setup.Has(SetupFrom.Project, SetupPart.Instructions);
    public Carried Setup { get; private init; } = Carried.Nothing;
    /// <summary>The variables at the actual start, including the working folder's settings. Only the offer enters the resume mark.</summary>
    public IReadOnlyDictionary<string, string>? StartedWith { get; init; }
    internal IEnumerable<string> Off => Disabled.Where(f => f != "plugins" || !Setup.Plugged(Start));

    public static Launch For(RunStart start, ProgramEnvironment required, Carried? setup = null)
    {
        setup ??= Carried.Nothing;
        // The home is the cast's, never one the system's environment carries.
        ArgumentException.ThrowIfNullOrWhiteSpace(ProgramEnvironment.Binding(start.Env, AccountHome, required.Comparer)?.Value);
        var env = required.Start(start.Env).ToImmutableDictionary(required.Comparer);
        ArgumentException.ThrowIfNullOrWhiteSpace(start.Cast.Model);
        var launch = new Launch("codex", [], start.Folder, env, start) { Setup = setup };
        // A project written for another maker still tells Codex its instructions.
        string[] settings = [launch.Docs ? "project_doc_fallback_filenames=[\"CLAUDE.md\"]" : "project_doc_max_bytes=0", "history.persistence=\"none\"", "hooks.PermissionRequest=[]",
            "hooks.PreToolUse=[]", "tools.experimental_request_user_input.enabled=false", .. launch.Off.Select(f => $"features.{f}=false"),
            // Both are the account's to set for the person's own use. A notifier starts a program, and the instructions are handed over by choice.
            "notify=[]", "developer_instructions=\"\"",
            .. Without.Where(left => start.Own[left.Key] == Cell.Refused).SelectMany(left => left.Value)];
        launch = launch with { Arguments = ["app-server", "--strict-config", .. settings.SelectMany(s => new[] { "-c", s })] };
        if (start.Mark is not { } mark) return launch;
        // The effective sandbox is known only after config/read. Reject a different offer before starting a tree.
        var (thread, sandbox, usual) = ReadMark(mark);
        if (mark != launch.Mark(thread, sandbox, usual)) throw new MarkRefusedException();
        return launch with { ResumeThread = thread, ExpectedSandbox = sandbox, ExpectedUsual = usual };
    }

    // The capture probe reads the same evidence that a resume checks.
    public static string? SandboxOf(Report.Ready? opening) =>
        opening?.Mark is { } mark && ReadMark(mark).Sandbox is { Length: > 0 } level ? level : null;

    static (string Thread, string Sandbox, string? Usual) ReadMark(string mark)
    {
        var parts = mark.Split(':');
        if (parts.Length < 4 || string.Join(':', parts[..^3]) is not { } thread || string.IsNullOrWhiteSpace(thread)) throw new MarkRefusedException();
        return (thread, parts[^3], parts[^2] is ['=', .. var usual] ? usual : null);
    }

    internal string? ResumeThread { get; private init; }
    internal string? ExpectedSandbox { get; private init; }
    internal string? ExpectedUsual { get; private init; }
    internal string ThreadMethod => ResumeThread == null ? "thread/start" : "thread/resume";
    internal ImmutableSortedDictionary<string, string> Doors { get; } = WireNames.Of(Start.Doors.Keys);

    /// <summary>The effort is not part of the offer: it is told to the thread at every opening. What Codex does without one is kept beside, to know it again.</summary>
    /// <param name="usual">That level (<see cref="Protocol.Usual"/>).</param>
    internal string Mark(string thread, string? sandbox, string? usual)
    {
        var offer = this with { Start = Start with { Cast = Start.Cast with { Effort = null } } };
        // Every part in an order of its own, so that the same offer put together in another one finds its thread. Of the variables only those the settings
        // name are the offer's: the system's change with whatever the person installs.
        var settings = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Program, Arguments, environment = Start.Env.OrderBy(p => p.Key, StringComparer.Ordinal), sandbox = sandbox ?? "",
            offered = Doors.Select(d => new { Name = d.Key, Door = d.Value, Offer = Start.Doors[d.Value].Offer() }), thread = offer.ThreadSettings(thread: ""),
            // The choice, and not what it held that day. A thread goes on when the person edits their instructions.
            setup = new { Personal = Start.Setup.Personal.Order(), Project = Start.Setup.Project.Order() },
        });
        var known = usual?.Contains(':') == false ? "=" + usual : "";
        return $"{thread}:{sandbox}:{known}:{Convert.ToHexStringLower(SHA256.HashData(settings))}";
    }

    internal object ThreadSettings(string? thread = null, Carried.Given? given = null, JsonArray? skillsOff = null)
    {
        var config = (JsonObject?)given?.Config.DeepClone() ?? [];
        if (Start.Cast.Effort is { } effort) config["model_reasoning_effort"] = effort;
        if (skillsOff is { Count: > 0 }) config["skills"] = new JsonObject { ["config"] = skillsOff.DeepClone() };
        var settings = new Dictionary<string, object?>
        {
            ["cwd"] = Folder, ["model"] = Start.Cast.Model, ["sandbox"] = "read-only",
            ["approvalsReviewer"] = "user", ["approvalPolicy"] = Approvals,
            ["config"] = config.Count > 0 ? config : null
        };
        if (given is not null && Setup.Told.AddRange(given.Told) is { IsEmpty: false } told) settings["developerInstructions"] = string.Join("\n\n", told);
        if (thread != null) settings["threadId"] = thread;
        else settings["dynamicTools"] = Doors.Select(d =>
        {
            var door = Start.Doors[d.Value];
            return new { type = "function", name = d.Key, description = door.Description, inputSchema = door.InputSchema };
        });
        return settings;
    }
}
