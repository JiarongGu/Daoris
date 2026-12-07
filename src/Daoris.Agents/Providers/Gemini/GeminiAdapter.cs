using System.Text.Json.Nodes;

namespace Daoris.Agents;

/// <summary>Gemini CLI (`@google/gemini-cli`, pinned at 0.72.1; it has no native program, so it runs under the toolchain's Node), driven over its ACP door (`--acp`) as one driver: this
/// folder holds all of it. It is signed in by an API key the owner pastes in the window, kept in the account's own folder (<see cref="Accounts.GiveKey"/>), checked with its model by Daoris
/// itself before any agent starts (<see cref="GeminiKeyCheck"/>), and handed to Gemini only in ACP `authenticate` `_meta["api-key"]` (<see cref="GeminiDialect"/>). Every launch takes it
/// over: its home is the account's folder (`GEMINI_CLI_HOME`, which holds no credential of Gemini's), its folder is untrusted (no project settings, hooks, stdio MCP servers, `.env` or
/// GEMINI.md of the repository's load), its approval mode is `default`, an admin policy that asks about every tool call is handed by flag and the settings that close what it loads on its
/// own by variable, both from Daoris's own folder for launches (<see cref="GeminiTakeover"/>), never written into the home or the copy. Every act then asks Daoris: Ask is the gate's,
/// Read allows reads alone, Full allows each act once. Declared absent: Daoris's served tools (Gemini takes no `acp` MCP server; a loopback HTTP one is a later slice), a resume
/// across accounts, a read of the remaining quota (limits are a Google project's, shown only in AI Studio), a reset time (its 429 names none), a thinking level for a model it does not know.</summary>
internal sealed class GeminiAdapter(string api = GeminiAdapter.Google) : AgentAdapter
{
    public const string Google = "https://generativelanguage.googleapis.com";
    const string Ask = "default";   // the mode it runs in, every run: yolo asks nothing, and plan cannot run in an untrusted folder

    public override AgentId Id { get; } = new("gemini-cli");
    public override string AccountKey => "gemini-cli";
    public override string? HomeVariable => "GEMINI_CLI_HOME";
    public override bool ChecksKey => true;
    public override string? ApiBase => api;
    public override string Program => "gemini";
    public override string Package => "@google/gemini-cli";
    public override string Pin => "0.72.1";
    // Passed through by name: 0.72.1 knows no Gemini 4 model, so it runs them with its older prompt and no thinking level.
    public override IReadOnlyList<string> Models => ["gemini-4-neon", "gemini-4-carbon", "gemini-4-hydrogen"];
    public override (string Name, string About)? ProviderWords => (AccountWords.ProviderGemini, AccountWords.ProviderGeminiAbout);
    public override string DisplayName => "Gemini CLI";
    public override string? ReadModeId => Ask;
    public override string? FullModeId => Ask;
    public override string? AskModeId => Ask;
    internal override AcpDialect Dialect => GeminiDialect.Instance;
    internal override Task<SignInWhy?> CheckKeyAsync(ApiEndpoint endpoint, CancellationToken ct) => GeminiKeyCheck.RefusalAsync(endpoint, ct);

    public override IReadOnlyList<string> Arguments(LaunchInput input) =>
        ["--acp", "--approval-mode", Ask, "--admin-policy", GeminiTakeover.Policy(input.Own), "--allowed-mcp-server-names", ServedTools.Name, .. input.Model is { } model ? new[] { "-m", model } : []];

    public override IReadOnlyDictionary<string, string> Needs(LaunchInput input) => new Dictionary<string, string>
    {
        ["GEMINI_CLI_SYSTEM_SETTINGS_PATH"] = GeminiTakeover.Settings(input.Own),
        ["GEMINI_CLI_TRUST_WORKSPACE"] = "false",   // outranks its trust file: the copy is untrusted
        ["GEMINI_CLI_NO_RELAUNCH"] = "true",   // no second process of its own
    };

    // Recorded from its source at 0.72.1, not from a run: its 429 reaches ACP as one fixed sentence with no reset; a key refused or missing is a sign-out.
    protected override IReadOnlyList<string> Openings => ["Rate limit exceeded", "API key not valid", "Gemini API key is missing"];

    public override Failure Read(string message, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (Matches(@"Rate limit exceeded", message)) return Limit(message, null, null, now, zone);
        if (Matches(@"API key not valid|API key is missing or not configured", message)) return new(EndKind.Access, null, null, message);
        if (Matches(@"overloaded|\b50[23]\b|UNAVAILABLE|ECONNRESET|ETIMEDOUT", message)) return new(EndKind.Transient, null, null, message);
        return new(EndKind.Fatal, null, null, message);
    }
}

/// <summary>The files a Gemini launch is handed from Daoris's own folder (never its home or the copy), the same for every launch: an admin policy, the highest tier, that asks the client
/// about every tool call and refuses `save_memory` (which writes the home's GEMINI.md); and system settings, which outrank the user's and the workspace's, closing what Gemini loads or
/// sends on its own: its updater, extensions, skills, hooks, sub-agents, the folder's `.env` and usage statistics.</summary>
static class GeminiTakeover
{
    const string AskAll = """
        # Daoris's admin policy for Gemini CLI: every tool call asks the client, whose gate answers it.
        [[rule]]
        toolName = "save_memory"
        decision = "deny"
        priority = 999

        [[rule]]
        toolName = "*"
        decision = "ask_user"
        priority = 998
        """;

    static readonly string Closed = new JsonObject
    {
        ["general"] = new JsonObject { ["enableAutoUpdate"] = false },
        ["admin"] = new JsonObject { ["extensions"] = new JsonObject { ["enabled"] = false } },
        ["skills"] = new JsonObject { ["enabled"] = false },
        ["hooksConfig"] = new JsonObject { ["enabled"] = false },
        ["experimental"] = new JsonObject { ["enableAgents"] = false },
        ["advanced"] = new JsonObject { ["ignoreLocalEnv"] = true },
        ["privacy"] = new JsonObject { ["usageStatisticsEnabled"] = false },
    }.ToJsonString();

    public static string Policy(string folder) => Kept(folder, "gemini-policy.toml", AskAll);
    public static string Settings(string folder) => Kept(folder, "gemini-settings.json", Closed);

    // Written whole where it is missing or differs, so a launch beside a running one never reads it half written.
    static string Kept(string folder, string name, string text)
    {
        var path = Path.Combine(folder, name);
        if (File.Exists(path) && File.ReadAllText(path) == text) return path;
        Directory.CreateDirectory(folder);
        var temp = path + "." + Guid.NewGuid().ToString("N")[..8];
        File.WriteAllText(temp, text);
        File.Move(temp, path, overwrite: true);
        return path;
    }
}
