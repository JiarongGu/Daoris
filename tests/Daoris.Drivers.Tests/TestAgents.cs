using System.Text.Json.Nodes;
using Daoris.Kernel;

namespace Daoris.Drivers.Tests;

/// <summary>The stand-in agents the tests register beside the shipped ones: the stub, which speaks Claude's words over the
/// protocol transport, and a variant of it whose turn can say no end, as Codex's can.</summary>
static class TestAgents
{
    public static readonly AgentId Stub = new("stub");
    public static readonly AgentId StubSecond = new("stub-second");
    /// <summary>The stub with no model list (any is asked of it), which plays back what a recording says.</summary>
    public static readonly AgentId StubReplay = new("stub-replay");
    /// <summary>The stub whose usage read is Codex's: the app-server's account and rate-limit reads, by the shipped Codex's own lines and readers.</summary>
    public static readonly AgentId StubCodex = new("stub-codex");

    /// <summary>The stub that is bare: none of the agent's own modes (a start in one is refused naming it), no usage probe, and a program on no path.</summary>
    public static readonly AgentId StubNoModes = new("stub-no-modes");

    public static IReadOnlyList<AgentAdapter> All { get; } = [.. AgentAdapter.Shipped, new StubAdapter(Stub), new StubAdapter(StubSecond), new StubAdapter(StubReplay, models: false), new StubAdapter(StubCodex, codexRead: true), new StubAdapter(StubNoModes, bare: true)];

    /// <summary>The tests' protection of a key, wired where the Host wires the system's: its bytes turned, so no file holds it in clear and no test needs Windows.</summary>
    public static readonly IProtection Protection = new TurnedBytes();

    sealed class TurnedBytes : IProtection
    {
        public byte[] Protect(byte[] data) => [.. data.Select(b => (byte)(b ^ 0x5A))];
        public byte[] Unprotect(byte[] data) => Protect(data);
    }

    /// <summary>A toolchain whose record names the program as each of the kinds: how the tests point a kind at a program.</summary>
    public static Toolchain Pointing(string home, string program, params string[] kinds)
    {
        new Daoris.Kernel.FileStore(home).Write("toolchain", kinds.ToDictionary(kind => kind, kind => new ToolEntry("stub", "stub", program, program)));
        return new Toolchain(home);
    }

    /// <summary>What the stub's usage read prints: windows as {lengthMinutes, used, resetsAt}.</summary>
    public static Used? ReadStubUsage(string line, DateTimeOffset now)
    {
        if (Json.Parse(line)?["windows"] is not JsonArray list) return null;
        return new Used(now, [.. list.OfType<JsonObject>().Select(w => new WindowUse(TimeSpan.FromMinutes(w["lengthMinutes"]!.GetValue<int>()),
            Json.Number(w["used"]) ?? 0, Json.Time(w["resetsAt"])))], UsageSource.Cli);
    }
}

sealed class StubAdapter(AgentId id, bool models = true, bool codexRead = false, string? machine = null, bool bare = false) : AgentAdapter
{
    public override string? MachineHome => machine;
    readonly ClaudeAdapter words = new(Path.GetTempPath());   // only its failure words are read

    public override AgentId Id { get; } = id;
    public override IReadOnlyList<string> Models => models ? ["stub-small", "stub-large"] : [];
    public override string AccountKey => bare ? "stub-no-modes" : codexRead ? "stub-codex" : "stub";
    public override string? HomeVariable => "DAORIS_STUB_HOME";
    public override string Program => bare ? "daoris-no-such-program" : "daoris-stub-agent";
    public override string? CredentialFile => ".credentials.json";
    public override string? ReadModeId => bare ? null : "read";
    public override string? FullModeId => bare ? null : "bypassPermissions";
    public override string? AskModeId => bare ? null : "default";   // Claude's, so a recorded Claude session plays back as it ran
    public override IEnumerable<string> SettingsFiles(string home, string cwd) => words.SettingsFiles(home, cwd);
    public override IReadOnlyList<string> Arguments(LaunchInput input) => ["acp"];
    public override IReadOnlyDictionary<string, string> Needs(LaunchInput input) => new Dictionary<string, string>();
    public override UsageProbe? Usage => bare ? null : codexRead
        ? AgentAdapter.For(AgentId.CodexAcp)!.Usage! with { Command = new Command(Program, ["app-server"]) }
        : new(new Command(Program, ["usage"]), [], UsageSource.Cli, TestAgents.ReadStubUsage);
    protected override IReadOnlyList<string> Openings => ["you(?:'|’)ve hit your ", "authentication required"];
    public override Failure Read(string message, DateTimeOffset now, TimeZoneInfo zone) => words.Read(message, now, zone);
}
