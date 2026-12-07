using System.Text.Json.Nodes;

namespace Daoris.Agents;

/// <summary>Gemini CLI (`@google/gemini-cli`, pinned at 0.72.1; it has no native program, so it runs under the toolchain's Node), driven over its ACP door (`--acp`) as one driver: this
/// folder holds all of it. It is signed in by an API key the owner pastes in the window, sealed in Daoris's own store (<see cref="Accounts.GiveKey"/>), checked with its model by Daoris
/// itself before any agent starts (<see cref="GeminiKeyCheck"/>), and handed to Gemini only in ACP `authenticate` `_meta["api-key"]` (<see cref="GeminiDialect"/>). Every launch takes it
/// over: its home is the account's folder (`GEMINI_CLI_HOME`, which holds no credential), its folder is untrusted (no project settings, hooks, stdio MCP servers or GEMINI.md of the
/// repository's load, and of its `.env` only the auth four), its approval mode is `default`, an admin policy that asks about every tool call is handed by flag from Daoris's own folder for
/// launches, and the settings that close what it loads on its own are the home's user settings, rewritten at each launch (<see cref="GeminiTakeover"/>). Every act then asks Daoris:
/// Ask is the gate's, Read allows reads alone, Full allows each act once. A machine whose own Gemini policies would discard the ask-all policy refuses the start. Declared absent:
/// Daoris's served tools (Gemini takes no `acp` MCP server; a loopback HTTP one is a later slice), a resume across accounts, a read of the remaining quota (limits are a Google
/// project's, shown only in AI Studio), a reset time (its 429 names none), a thinking level for a model it does not know.</summary>
internal sealed class GeminiAdapter(string api = GeminiAdapter.Google, string? machine = null) : AgentAdapter
{
    public const string Google = "https://generativelanguage.googleapis.com";
    const string Ask = "default";   // the mode it runs in, every run: yolo asks nothing, and plan cannot run in an untrusted folder

    public override AgentId Id { get; } = new("gemini-cli");
    public override string AccountKey => "gemini-cli";
    public override string? HomeVariable => "GEMINI_CLI_HOME";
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
    // Its maker's keys and switches; Google's plain settings (`GOOGLE_CLOUD_PROJECT`, `GOOGLE_CLOUD_LOCATION`) stay with any agent that inherits them.
    public override (IReadOnlyList<string> Prefixes, IReadOnlyList<string> Names) MakersVariables =>
        (["GEMINI"], ["GOOGLE_API_KEY", "GOOGLE_GENAI_API_KEY", "GOOGLE_APPLICATION_CREDENTIALS", "GOOGLE_CLOUD_ACCESS_TOKEN"]);
    internal override AcpDialect Dialect => GeminiDialect.Instance;
    internal override Task<SignInWhy?> CheckKeyAsync(string model, string key, CancellationToken ct) => GeminiKeyCheck.RefusalAsync(api, model, key, ct);

    // Its machine-wide folder (`storage.ts` getSystemConfigDir); its `policies` are the admin tier, and no variable or flag moves them.
    string MachineFolder => machine ?? (OperatingSystem.IsWindows() ? @"C:\ProgramData\gemini-cli" : OperatingSystem.IsMacOS() ? "/Library/Application Support/GeminiCli" : "/etc/gemini-cli");

    // `policy/config.ts` (0.72.1) ignores `--admin-policy` once the machine's policy folder holds any `.toml`, and its read tools are then allowed without an ask.
    public override string? MachineRefusal()
    {
        var policies = Path.Combine(MachineFolder, "policies");
        return Directory.Exists(policies) && Directory.EnumerateFiles(policies, "*.toml").Any()
            ? $"this machine's own Gemini CLI policies in {policies} make Gemini CLI drop Daoris's policy that asks about every act, so its acts would not all reach Daoris; it is not started while they are there"
            : null;
    }

    public override IReadOnlyList<string> Arguments(LaunchInput input) =>
        ["--acp", "--approval-mode", Ask, "--admin-policy", GeminiTakeover.Policy(input.Own), "--allowed-mcp-server-names", ServedTools.Name, .. input.Model is { } model ? new[] { "-m", model } : []];

    public override IReadOnlyDictionary<string, string> Needs(LaunchInput input)
    {
        GeminiTakeover.Home(input.Home);
        return new Dictionary<string, string>
        {
            ["GEMINI_CLI_TRUST_WORKSPACE"] = "false",   // outranks its trust file: the copy is untrusted
            ["GEMINI_CLI_NO_RELAUNCH"] = "true",   // no second process of its own
        };
    }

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

/// <summary>What a Gemini launch states. An admin policy, the highest tier, from Daoris's own folder by `--admin-policy` (never the home or the copy), the same for every launch: it asks
/// the client about every tool call and refuses `save_memory` (which writes the home's GEMINI.md). And the home's user settings (`.gemini/settings.json`), rewritten at each launch:
/// Gemini skips a system settings file its user owns (`settings.ts` loadSystemFile through `security.ts`: owner Administrators or SYSTEM, no other writer), and reads the user's with no
/// such check; they close its updater, extensions, skills, hooks, sub-agents, the folder's `.env` (`advanced.ignoreLocalEnv`; `--ignore-env` is sniffed from its arguments but refused
/// by its strict parser) and usage statistics. Its global memory (`memoryDiscovery.ts`, read whatever the folder's trust) and the home's `.env` files (read even with
/// `ignoreLocalEnv`) are removed: the home holds none Daoris did not write.</summary>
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

    const string Memory = "GEMINI.md";

    static JsonObject Closed() => new()
    {
        ["general"] = new JsonObject { ["enableAutoUpdate"] = false },
        ["admin"] = new JsonObject { ["extensions"] = new JsonObject { ["enabled"] = false } },
        ["skills"] = new JsonObject { ["enabled"] = false },
        ["hooksConfig"] = new JsonObject { ["enabled"] = false },
        ["experimental"] = new JsonObject { ["enableAgents"] = false },
        ["advanced"] = new JsonObject { ["ignoreLocalEnv"] = true },
        ["privacy"] = new JsonObject { ["usageStatisticsEnabled"] = false },
        ["context"] = new JsonObject { ["fileName"] = Memory },
    };

    public static string Policy(string folder) => Kept(Path.Combine(folder, "gemini-policy.toml"), AskAll);

    /// <summary>The home as a launch leaves it: its user settings Daoris's (what Gemini itself wrote of its sign-in kept), and no memory or `.env` file.</summary>
    public static void Home(string home)
    {
        var own = Path.Combine(home, ".gemini");
        foreach (var file in new[] { Path.Combine(own, Memory), Path.Combine(own, ".env"), Path.Combine(home, ".env") }.Where(File.Exists)) File.Delete(file);
        var path = Path.Combine(own, "settings.json");
        var settings = Closed();
        if (File.Exists(path) && Json.Parse(File.ReadAllText(path))?["security"] is { } security) settings["security"] = security.DeepClone();   // `authenticate` writes its auth type there
        Kept(path, settings.ToJsonString());
    }

    // Written whole where it is missing or differs, so a launch beside a running one never reads it half written.
    static string Kept(string path, string text)
    {
        if (File.Exists(path) && File.ReadAllText(path) == text) return path;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N")[..8];
        File.WriteAllText(temp, text);
        File.Move(temp, path, overwrite: true);
        return path;
    }
}
