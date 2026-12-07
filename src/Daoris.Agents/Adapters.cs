using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Daoris.Agents;

/// <summary>What an adapter makes of a failure message. Unread words are Fatal. For Limit, ResetsAt is when the limit is believed to
/// lift, already worked out from the message's reset clause.</summary>
internal sealed record Failure(EndKind Kind, string? Family, DateTimeOffset? ResetsAt, string Raw)
{
    public IReadOnlyList<RunFact> ToFacts(DateTimeOffset at) => Kind switch
    {
        EndKind.Limit => [new Limited(at, Family, ResetsAt, Raw), new Ended(at, Kind, Raw)],
        EndKind.Access => [new SignedOut(at, Raw), new Ended(at, Kind, Raw)],
        _ => [new Ended(at, Kind, Raw)],
    };
}

/// <summary>One per agent: how it is launched and what its failure words mean. Each table holds only
/// sentences recorded from that agent.</summary>
internal abstract class AgentAdapter
{
    static readonly AgentAdapter[] All = [.. In(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))];

    /// <summary>The shipped agents with the machine's own sign-ins kept under `profile` (the user's profile folder), so a test can keep them under its scratch.</summary>
    public static IReadOnlyList<AgentAdapter> ShippedIn(string profile) => In(profile);

    static AgentAdapter[] In(string profile) => [new ClaudeAdapter(profile), new CodexAdapter(profile), new OpenAiAdapter(), new GeminiAdapter()];

    /// <summary>The agents Daoris ships. A fleet and its accounts may be given more (the tests register their stand-in).</summary>
    public static IReadOnlyList<AgentAdapter> Shipped => All;
    public static AgentAdapter? For(AgentId id) => All.FirstOrDefault(a => a.Id == id);

    public abstract AgentId Id { get; }
    public virtual IReadOnlyList<string> Models => [];
    public virtual UsageProbe? Usage => null;
    /// <summary>The id of the agent's own read-only mode, set with `session/set_mode`; null for an agent that has none.</summary>
    public virtual string? ReadModeId => null;
    /// <summary>The id of the agent's own no-ask mode (every permission pre-approved by the agent itself); null for an agent that has none.</summary>
    public virtual string? FullModeId => null;
    /// <summary>The id of the agent's own ask mode (each act it asks about is sent as `session/request_permission`); null for an agent that has none.</summary>
    public virtual string? AskModeId => null;
    /// <summary>The files whose allow rules the agent honours without asking, for an account's home and a working directory; none for an agent that reads none.</summary>
    public virtual IEnumerable<string> SettingsFiles(string home, string cwd) => [];

    /// <summary>What a mode an ACP agent reports means for the run's asks, and whether the agent's own settings allow some acts without asking.</summary>
    public ModeRan Ran(string mode, string home, string cwd) => new(mode, mode == AskModeId ? Asking.Asks : mode == FullModeId ? Asking.Full : mode == ReadModeId ? Asking.ReadOnly
        : Asking.Own, SettingsFiles(home, cwd).Any(AcpShapes.Allows));
    /// <summary>The door a run of this agent is driven through: the ACP door, unless the agent is driven natively.</summary>
    internal virtual IDoor Door(DoorStart start) => new AcpDoor(start);
    /// <summary>The agent's own command a native door starts instead of its program (Codex's `app-server`); null for an agent run by its ACP program.</summary>
    public virtual Command? Native => null;
    /// <summary>The accounts this agent runs under.</summary>
    public abstract string AccountKey { get; }
    public abstract string? HomeVariable { get; }
    /// <summary>The folder the agent keeps its own sign-in in on this machine when no account home is named; none for a kind signed in by a key.</summary>
    public virtual string? MachineHome => null;
    /// <summary>The file in the account's home that holds the agent's stored sign-in, where its refresh token is single-use (so a start and a read
    /// are guarded, <see cref="SignInGuard"/>); null for an agent that has none.</summary>
    public virtual string? CredentialFile => null;
    /// <summary>True for a kind whose sign-ins run one at a time on the machine (Codex's browser login takes one localhost port, and a second login cancels the first).</summary>
    public virtual bool OneSignInAtATime => false;
    /// <summary>True for a kind signed in by a key, which sign-in checks against the endpoint before any agent starts (<see cref="CheckKeyAsync"/>).</summary>
    public virtual bool ChecksKey => false;
    /// <summary>The address of the API a kind signed in by a key is held by, where the kind names one itself; null where the endpoint is configured (the OpenAI-compatible kind's).</summary>
    public virtual string? ApiBase => null;
    /// <summary>Why the endpoint refuses the key (and, where the kind checks one, its model), by a check of Daoris's own before any agent starts; null where it accepts or gave no reading.</summary>
    internal virtual async Task<SignInWhy?> CheckKeyAsync(ApiEndpoint endpoint, CancellationToken ct) => await KeyCheck.AcceptedAsync(endpoint, ct) == false ? SignInWhy.KeyRefused : null;
    /// <summary>How the agent's ACP answers and asks differ from the shape Claude's and Codex's adapters share.</summary>
    internal virtual AcpDialect Dialect => AcpDialect.Standard;
    /// <summary>Who the agent's own sign-in says the account in `home` is signed in as, from the profile it keeps there beside its credential (never the credential
    /// itself); null for an agent that keeps none (Codex's one record of who signed in is its credential, `auth.json`, so it says nothing here).</summary>
    public virtual AccountIdentity? Identity(string home) => null;
    public abstract string Program { get; }
    /// <summary>The npm package that is this agent's adapter, which Daoris installs and updates itself; null for an agent that has none.</summary>
    public virtual string? Package => null;
    /// <summary>The version of the package an install and an update take, where the agent is pinned; null takes the newest.</summary>
    public virtual string? Pin => null;
    /// <summary>The catalogue keys of the provider's name and of the line that says what it is; null for an agent with no words of its own.</summary>
    public virtual (string Name, string About)? ProviderWords => null;
    /// <summary>The name the window and an account's tag give the agent ("Claude Code"): a product's name, one word in both languages, the same as its `agents.provider.*` entry; an agent with none is its id.</summary>
    public virtual string DisplayName => Id.Value;
    /// <summary>The name of the agent's own command line program (its usage read starts it); null when it has none.</summary>
    public virtual string? CliName => null;
    /// <summary>The agent's own command line program inside an install of its package, or null where the install holds none.</summary>
    public virtual string? FindCli(string install) => null;
    /// <summary>The arguments of a launch, worked out for it (the model asked, the files of the launch's own folder).</summary>
    public virtual IReadOnlyList<string> Arguments(LaunchInput input) => [];
    /// <summary>Variables this agent needs beyond the account's home.</summary>
    public abstract IReadOnlyDictionary<string, string> Needs(LaunchInput input);

    /// <summary>Reads the words of an error reply or a process exit: every table applies, and unread words are Fatal.</summary>
    public abstract Failure Read(string message, DateTimeOffset now, TimeZoneInfo zone);
    /// <summary>The beginnings of the recorded limit and sign-out sentences, as patterns.</summary>
    protected abstract IReadOnlyList<string> Openings { get; }

    /// <summary>Reads the last message of a turn that ended normally: only the limit and sign-out tables apply, and only to a message
    /// that begins with a recorded form. Anything else, transient or fatal words included, is the agent's answer, not a failure.</summary>
    public Failure? ReadFinal(string message, DateTimeOffset now, TimeZoneInfo zone)
    {
        var text = message.Trim();
        if (!Openings.Any(opening => Regex.IsMatch(text, "^(?:" + opening + ")", RegexOptions.IgnoreCase))) return null;
        return Read(text, now, zone) is { Kind: EndKind.Limit or EndKind.Access } failure ? failure : null;
    }

    protected static Failure Limit(string raw, string? family, string? clause, DateTimeOffset now, TimeZoneInfo zone) =>
        new(EndKind.Limit, family, ResetClause.LiftsAt(clause is null ? null : ResetClause.Parse(clause, now, zone), now), raw);

    protected static bool Matches(string pattern, string text) => Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase);
}

internal sealed record Command(string Program, IReadOnlyList<string> Arguments);

/// <summary>A usage read that spends no model turn: what to start, what to send it, and what a line of its output means.</summary>
internal sealed record UsageProbe(Command Command, IReadOnlyList<string> Input, UsageSource Source, Func<string, DateTimeOffset, Used?> Read)
{
    /// <summary>Who the answer line says the account is signed in as (a <see cref="Told"/> with none for a sign-out), or null where the line says nothing of it.</summary>
    public Func<string, Told?>? Who { get; init; }
}

/// <summary>A probe's word on who an account is signed in as: none where it is signed out or the read failed.</summary>
internal sealed record Told(AccountIdentity? Who);

/// <summary>Claude, run as its ACP adapter. Its usage read is Claude's own CLI (the `claude` program, or the configured
/// executable), the only use of Claude's native pipe.</summary>
internal sealed class ClaudeAdapter(string profile) : AgentAdapter
{
    public const string Cli = "claude";

    static readonly Regex Hit = new(@"you(?:'|’)ve hit your (?<what>session|weekly|individual spend|[\w.\- ]+?) limit(?:.*?resets (?<clause>.+?))?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline);
    static readonly string[] NotFamilies = ["session", "weekly", "individual spend"];

    public override AgentId Id => AgentId.ClaudeCode;
    public override string AccountKey => AgentId.ClaudeCode.Value;
    public override string? HomeVariable => "CLAUDE_CONFIG_DIR";
    public override string? MachineHome => Path.Combine(profile, ".claude");
    public override string Program => "claude-code-acp";
    public override string? CredentialFile => ".credentials.json";
    public override string Package => "@agentclientprotocol/claude-agent-acp";
    public override (string Name, string About)? ProviderWords => (AccountWords.ProviderClaude, AccountWords.ProviderClaudeAbout);
    public override string DisplayName => "Claude Code";
    public override string CliName => Cli;
    // The adapter's SDK brings Claude's own program as an optional package named for the platform.
    public override string? FindCli(string install) =>
        Directory.Exists(Path.Combine(install, "node_modules", "@anthropic-ai"))
            ? Directory.GetDirectories(Path.Combine(install, "node_modules", "@anthropic-ai"), "claude-agent-sdk-*")
                .SelectMany(folder => new[] { "claude.exe", "claude" }.Select(file => Path.Combine(folder, file))).FirstOrDefault(File.Exists)
            : null;
    public override string? ReadModeId => "plan";
    public override string? FullModeId => "bypassPermissions";
    public override string? AskModeId => "default";   // with none set it starts in `auto`, which asks nothing (recorded 2026-12-02)
    // Where the adapter reads settings (claude-agent-acp's `settings.js`): the account's own, the working directory's project and local ones, and the managed policy.
    public override IEnumerable<string> SettingsFiles(string home, string cwd) =>
    [
        Path.Combine(home, "settings.json"), Path.Combine(cwd, ".claude", "settings.json"), Path.Combine(cwd, ".claude", "settings.local.json"),
        OperatingSystem.IsWindows() ? @"C:\Program Files\ClaudeCode\managed-settings.json"
            : OperatingSystem.IsMacOS() ? "/Library/Application Support/ClaudeCode/managed-settings.json" : "/etc/claude-code/managed-settings.json",
    ];
    protected override IReadOnlyList<string> Openings => ["you(?:'|’)ve hit your ", "authentication required"];

    // Claude's own sign-in writes who signed in to `.claude.json` in its folder (`oauthAccount`; its tokens are in `.credentials.json`, never read here); the machine's own,
    // made with no folder named, keeps that file beside the folder, in the user's profile.
    public override AccountIdentity? Identity(string home) => AccountIdentity.Newest(
        string.Equals(Path.GetFullPath(home).TrimEnd('\\', '/'), Path.GetFullPath(MachineHome!), StringComparison.OrdinalIgnoreCase)
            ? [Path.Combine(home, ".claude.json"), Path.Combine(profile, ".claude.json")] : [Path.Combine(home, ".claude.json")],
        file => file["oauthAccount"] is { } who ? AccountIdentity.Of(Json.Str(who["displayName"]), Json.Str(who["emailAddress"]), Json.Str(who["organizationName"])) : null);

    public override UsageProbe Usage => new(
        new Command(Cli, ["--system-prompt-snapshot", "off", "-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose"]),
        ["{\"type\":\"control_request\",\"request_id\":\"daoris-usage\",\"request\":{\"subtype\":\"get_usage\"}}"],
        UsageSource.Cli, UsageReads.Claude);

    public override IReadOnlyDictionary<string, string> Needs(LaunchInput input)
    {
        var needs = new Dictionary<string, string>
        {
            ["DISABLE_UPDATES"] = "1",
            ["DISABLE_AUTOUPDATER"] = "1",
            ["ENABLE_TOOL_SEARCH"] = "false",
        };
        if (input.Cli is { } cli) needs["CLAUDE_CODE_EXECUTABLE"] = cli;
        return needs;
    }

    public override Failure Read(string message, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (Hit.Match(message) is { Success: true } hit)
        {
            var what = hit.Groups["what"].Value;
            var family = NotFamilies.Contains(what, StringComparer.OrdinalIgnoreCase) ? null : what;
            var clause = hit.Groups["clause"].Success ? hit.Groups["clause"].Value : null;
            return Limit(message, family, clause, now, zone);
        }
        if (Matches(@"(^|: )authentication required", message)) return new(EndKind.Access, null, null, message);
        if (Matches(@"overloaded|API Error: 5\d\d|ECONNRESET|ETIMEDOUT|socket hang up|temporarily unavailable", message))
            return new(EndKind.Transient, null, null, message);
        return new(EndKind.Fatal, null, null, message);
    }
}

/// <summary>Codex, driven natively over its CLI's `app-server` (<see cref="CodexDoor"/>, D406): a limit, a sign-out and an overload arrive typed (`codexErrorInfo`, the rate-limit
/// snapshot), so only what a process that exited wrote to its error stream is read from words here. It signs in over app-server too (<see cref="CodexDoor.SignInAsync"/>); until the native
/// install, the codex-acp package is still what is installed and updated, and where the CLI comes from. Every setting a run needs is stated for its session (a `-c` before `app-server`, the
/// environment, the thread's open): Daoris writes nothing into the account's home, and the open states the copy's folders untrusted, so Codex marks none of them trusted there itself.</summary>
internal sealed class CodexAdapter(string profile) : AgentAdapter
{
    // What Codex is told on the system it runs on, keyed by the system: the settings given before `app-server`, whether its sandbox runs a command under a token that does not own the
    // copy, so git is told the copy is safe (LaunchEnvironment.SafeToGit), and what root is told when a writable session's first turn shows nothing for a while. On Windows the sandbox is the
    // unelevated one, a restricted token made from the user's own that needs no administrator's setup: without it read-only and workspace-write refuse every command there; and the first
    // workspace-write command in an account's home sat for minutes with no frame while Codex prepared it (trial of 2026-12-07, 0.172 and 0.174).
    static readonly (OSPlatform System, string[] Settings, bool OtherToken, string? Preparing)[] Systems =
        [(OSPlatform.Windows, ["-c", "windows.sandbox=\"unelevated\""], true, AccountWords.CodexSandboxPreparing)];
    static readonly (string[] Settings, bool OtherToken, string? Preparing) Here =
        Systems.Where(s => RuntimeInformation.IsOSPlatform(s.System)).Select(s => (s.Settings, s.OtherToken, s.Preparing)).FirstOrDefault(([], false, null));

    /// <summary>The catalogue key of what root is told when a writable session's first turn shows nothing for a while on this system; null where nothing is said.</summary>
    public string? Preparing => Here.Preparing;

    static readonly Command AppServer = new("codex", ["app-server"]), Run = new("codex", [.. Here.Settings, "app-server"]);

    internal override IDoor Door(DoorStart start) => new CodexDoor(start);
    public override Command? Native => Run;
    public override bool OneSignInAtATime => true;

    public override AgentId Id => AgentId.CodexAcp;
    public override string AccountKey => "codex";
    public override string? HomeVariable => "CODEX_HOME";
    public override string? MachineHome => Path.Combine(profile, ".codex");
    public override string Program => "codex-acp";
    public override string Package => "@agentclientprotocol/codex-acp";
    public override (string Name, string About)? ProviderWords => (AccountWords.ProviderCodex, AccountWords.ProviderCodexAbout);
    public override string DisplayName => "Codex";
    public override string CliName => "codex";
    // The adapter depends on the Codex CLI package, which installs beside it.
    public override string? FindCli(string install) =>
        new[] { Path.Combine(install, "node_modules", "@openai", "codex", "bin", "codex.js") }.FirstOrDefault(File.Exists);
    // Its modes as its ACP adapter named them, so a start of each is taken; the door states each as a sandbox and approvals (`CodexShapes.PolicyOf`) and reports what the thread opened with.
    public override string? ReadModeId => "read-only";
    public override string? FullModeId => "agent-full-access";
    public override string? AskModeId => "read-only";   // read-only with approvals on request: every change or network act reaches the gate
    protected override IReadOnlyList<string> Openings => ["not logged in"];

    public override UsageProbe Usage => new(AppServer,
    [
        "{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"daoris\",\"version\":\"0\"}}}",
        "{\"method\":\"initialized\"}",
        "{\"id\":3,\"method\":\"account/read\",\"params\":{\"refreshToken\":false}}",
        "{\"id\":2,\"method\":\"account/rateLimits/read\"}",
    ], UsageSource.AppServer, UsageReads.Codex) { Who = UsageReads.CodexWho };
    public override IReadOnlyDictionary<string, string> Needs(LaunchInput input) => Here.OtherToken ? LaunchEnvironment.SafeToGit(input) : new Dictionary<string, string>();

    public override Failure Read(string message, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (Matches(@"not logged in", message)) return new(EndKind.Access, null, null, message);
        if (Matches(@"at capacity|overloaded|ECONNRESET|stream disconnected", message)) return new(EndKind.Transient, null, null, message);
        return new(EndKind.Fatal, null, null, message);
    }

}

/// <summary>Any OpenAI-compatible API, held by a base URL, a model and a key: an ACP harness program is given the three, each in its own
/// variable, the key only there. DeepSeek is the first configuration of this kind. With no key the harness says so.</summary>
internal sealed class OpenAiAdapter : AgentAdapter
{
    public const string BaseUrlVariable = "DAORIS_API_BASE_URL", ModelVariable = "DAORIS_API_MODEL", KeyVariable = "DAORIS_API_KEY";

    public override AgentId Id => AgentId.OpenAiCompatible;
    public override string AccountKey => "openai-compatible";
    public override string? HomeVariable => null;
    public override bool ChecksKey => true;
    public override string Program => "openai-acp";
    protected override IReadOnlyList<string> Openings => ["no key"];

    public override IReadOnlyDictionary<string, string> Needs(LaunchInput input) =>
        input.Endpoint is { } e
            ? new Dictionary<string, string> { [BaseUrlVariable] = e.BaseUrl, [ModelVariable] = e.Model, [KeyVariable] = e.Key }
            : new Dictionary<string, string>();

    public override Failure Read(string message, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (Matches(@"\bno key\b", message)) return new(EndKind.Access, null, null, message);
        // Not recorded: no sentence of this kind is recorded yet. Each row below is a guess ("no key" first, then the status codes a
        // provider returns), until a recorded message replaces it.
        if (Matches(@"\b429\b|rate limit", message)) return Limit(message, null, null, now, zone);
        if (Matches(@"overloaded|\b50[23]\b|timed? ?out|ECONNRESET", message)) return new(EndKind.Transient, null, null, message);
        return new(EndKind.Fatal, null, null, message);
    }
}
