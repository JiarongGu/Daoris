using System.Text.Json.Nodes;

namespace Daoris.Agents.Tests;

/// <summary>The stand-in agents the tests register beside the shipped ones: the stub, which speaks Claude's words over the
/// protocol door, and a variant of it whose turn can say no end, as Codex's can.</summary>
static class TestAgents
{
    public static readonly AgentId Stub = new("stub");
    public static readonly AgentId StubQuiet = new("stub-quiet");
    /// <summary>The stub with no model list (any is asked of it), which plays back what a recording says.</summary>
    public static readonly AgentId StubReplay = new("stub-replay");
    /// <summary>The stub whose usage read is Codex's: the app-server's account and rate-limit reads, by the shipped Codex's own lines and readers.</summary>
    public static readonly AgentId StubCodex = new("stub-codex");

    public static IReadOnlyList<AgentAdapter> All { get; } = [.. AgentAdapter.Shipped, new StubAdapter(Stub, quiet: false), new StubAdapter(StubQuiet, quiet: true), new StubAdapter(StubReplay, quiet: false, models: false), new StubAdapter(StubCodex, quiet: false, codexRead: true)];

    /// <summary>A toolchain whose record names the program as each of the kinds: how the tests point a kind at a program.</summary>
    public static Toolchain Pointing(string home, string program, params string[] kinds)
    {
        new Daoris.Kernel.FileStore(home).Write("toolchain", kinds.ToDictionary(kind => kind, kind => new ToolEntry("stub", "stub", program, program)));
        return new Toolchain(home);
    }

    /// <summary>What the stub's usage read prints: windows as {window, used, resetsAt}.</summary>
    public static IReadOnlyList<WindowUse>? ReadStubUsage(string line, DateTimeOffset now)
    {
        if (Json.Parse(line)?["windows"] is not JsonArray list) return null;
        return [.. list.OfType<JsonObject>().Select(w => new WindowUse(w["window"]!.GetValue<string>(), Json.Number(w["used"]) ?? 0, Json.Time(w["resetsAt"])))];
    }
}

sealed class StubAdapter(AgentId id, bool quiet, bool models = true, bool codexRead = false) : AgentAdapter
{
    readonly ClaudeAdapter words = new(Path.GetTempPath());   // only its failure words are read

    public override AgentId Id { get; } = id;
    public override IReadOnlyList<string> Models => models ? ["stub-small", "stub-large"] : [];
    public override string AccountKey => codexRead ? "stub-codex" : "stub";
    public override string? HomeVariable => "DAORIS_STUB_HOME";
    public override string Program => "daoris-stub-agent";
    public override string? CredentialFile => ".credentials.json";
    public override string? ReadModeId => "read";
    public override string? FullModeId => "bypassPermissions";
    public override string? AskModeId => "default";   // Claude's, so a recorded Claude session plays back as it ran
    public override IEnumerable<string> SettingsFiles(string home, string cwd) => words.SettingsFiles(home, cwd);
    public override IReadOnlyList<string> Arguments => ["acp"];
    public override bool QuietEndsTurn => quiet;
    public override IReadOnlyDictionary<string, string> Needs(LaunchInput input) =>
        input.Endpoint is { } e ? new Dictionary<string, string> { [OpenAiAdapter.KeyVariable] = e.Key } : new Dictionary<string, string>();
    public override UsageProbe Usage => codexRead
        ? AgentAdapter.For(AgentId.CodexAcp)!.Usage! with { Command = new Command(Program, ["app-server"]) }
        : new(new Command(Program, ["usage"]), [], TestAgents.ReadStubUsage);
    protected override IReadOnlyList<string> Openings => ["you(?:'|’)ve hit your ", "authentication required"];
    public override Failure Read(string message, DateTimeOffset now, TimeZoneInfo zone) => words.Read(message, now, zone);
}
