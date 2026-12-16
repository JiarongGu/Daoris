using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Daoris.Kernel;
using Xunit;

namespace Daoris.Drivers.Tests;

/// <summary>Gemini CLI as one driver, against the stub started as Gemini CLI is (`--acp`), answering from a `replay.json` shaped as Gemini CLI 0.72.1 answers. Not recorded: no real
/// Gemini ran; each shape is read from its source at v0.72.1 (`acpRpcDispatcher.ts`, `acpSessionManager.ts`, `acpSession.ts`, `acpUtils.ts`): auth methods with the API key's, a session's
/// modes and models and no config options, an ask that names no tool, a retry's reset, snake_case usage, the fixed 429.</summary>
public class GeminiTests
{
    static readonly AgentId Gemini = new("gemini-cli");
    const string Key = "AIza-test-key-1", Model = "gemini-4-neon";

    static JsonObject Answer(JsonNode result, params JsonNode[] updates) => new() { ["result"] = result, ["updates"] = new JsonArray(updates) };

    static JsonObject Replay(JsonObject? prompt = null) => new()
    {
        ["initialize"] = Answer(JsonNode.Parse("""
            {"protocolVersion":1,"agentInfo":{"name":"gemini-cli","version":"0.72.1"},"agentCapabilities":{"loadSession":true},
             "authMethods":[{"id":"oauth-personal","name":"Log in with Google"},{"id":"gemini-api-key","name":"Use Gemini API key","_meta":{"api-key":{"provider":"google"}}},
                            {"id":"vertex-ai","name":"Vertex AI"},{"id":"cloud-shell","name":"Cloud Shell"}]}
            """)!),
        ["authenticate"] = Answer(new JsonObject()),
        ["session/new"] = Answer(JsonNode.Parse("""
            {"sessionId":"g-1","modes":{"currentModeId":"default","availableModes":[{"id":"default","name":"Default"},{"id":"autoEdit","name":"Auto edit"},{"id":"yolo","name":"YOLO"},{"id":"plan","name":"Plan"}]},
             "models":{"currentModelId":"gemini-4-neon","availableModels":[{"modelId":"auto","name":"Auto"},{"modelId":"gemini-4-neon","name":"gemini-4-neon"}]}}
            """)!),
        ["session/set_mode"] = Answer(new JsonObject()),
        ["session/prompt"] = prompt ?? Answer(Stop()),
    };

    static JsonNode Stop() => JsonNode.Parse("""
        {"stopReason":"end_turn","usage":{"inputTokens":120,"outputTokens":30,"cachedReadTokens":20,"thoughtTokens":5},
         "_meta":{"quota":{"model_usage":[{"model":"gemini-4-neon-001","token_count":{"input_tokens":100,"output_tokens":30}},{"model":"gemini-3.8-flash-lite","token_count":{"input_tokens":20,"output_tokens":5}}]}}}
        """)!;

    static JsonNode Chunk(string text, bool reset = false) => JsonNode.Parse(
        $$"""{"sessionUpdate":"agent_message_chunk","content":{"type":"text","text":"{{text}}"}{{(reset ? ",\"_meta\":{\"retry\":1,\"reset\":true}" : "")}}}""")!;

    // An ask as Gemini sends one: kind, title, places and the diff, no tool name and no raw input; allow always, allow once and reject once. A shell call's title is its command
    // (`ShellToolInvocation.getDisplayTitle` returns `params.command`, and `acpSession.ts` titles the ask with it).
    static JsonNode Ask(string kind, string title, string? place) => new JsonObject
    {
        ["ask"] = new JsonObject
        {
            ["toolCall"] = new JsonObject { ["toolCallId"] = kind + "-1", ["title"] = title, ["kind"] = kind, ["status"] = "pending", ["locations"] = place is null ? new JsonArray() : new JsonArray(new JsonObject { ["path"] = place }) },
            ["options"] = JsonNode.Parse("""[{"optionId":"proceed_always","name":"Allow always","kind":"allow_always"},{"optionId":"proceed_once","name":"Allow","kind":"allow_once"},{"optionId":"cancel","name":"Reject","kind":"reject_once"}]"""),
        },
    };

    // Gemini registered over the API a test names (none answers at the default) and a machine folder of the test's own, beside the stand-ins.
    static Harness Fleet(Scratch record, string? api = null, IReadOnlyDictionary<string, string>? inherited = null, Action<string>? log = null) =>
        new(adapters: dir => [.. TestAgents.All.Where(a => a.Id != Gemini), new GeminiAdapter(api ?? "http://127.0.0.1:9", Path.Combine(dir, "machine"))],
        with: o => o with
        {
            Inherited = new Dictionary<string, string>(inherited ?? new Dictionary<string, string>())
                { ["PATH"] = Environment.GetEnvironmentVariable("PATH") ?? "", ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot") ?? "", ["STUB_RECORD"] = record.Path },
            Log = log ?? o.Log,
        });

    static AccountId Account(Harness h, JsonObject replay, bool keyed = true)
    {
        var id = h.Accounts.Add(Gemini, h.Home("g"));
        if (keyed) h.Accounts.GiveKey(id, Key, Model);
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(h.Home("g")).FullName, "replay.json"), replay.ToJsonString());
        return id;
    }

    static IEnumerable<JsonObject> Requests(Harness h) =>
        File.ReadAllLines(Path.Combine(h.Home("g"), "requests.jsonl")).Select(l => JsonNode.Parse(l)!.AsObject());

    static string Shell => OperatingSystem.IsWindows() ? "PowerShell" : "Bash";   // Gemini runs a command under PowerShell on Windows, bash elsewhere (`shell-utils.ts` getShellConfiguration)

    [Fact]
    public async Task A_session_gets_its_key_only_through_authenticate_before_it_opens_untrusted_asking_every_act_on_the_model_named()
    {
        using var record = new Scratch();
        await using var h = Fleet(record);
        var account = Account(h, Replay());

        var (run, facts) = await h.Start(h.Request("hello", Gemini, account, Model) with { Mode = RunMode.Ask, WorkingDirectory = Directory.CreateDirectory(h.Dir.Sub("copy")).FullName });
        await facts.ThroughTurn();

        var methods = Requests(h).Select(r => r["method"]!.GetValue<string>()).ToList();
        Assert.True(methods.IndexOf("authenticate") is var auth and >= 0 && auth < methods.IndexOf("session/new"));
        var authenticate = Requests(h).Single(r => r["method"]!.GetValue<string>() == "authenticate")["params"]!;
        var marker = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Key)));   // the stub keeps only that this key arrived
        Assert.Equal(("gemini-api-key", marker), (authenticate["methodId"]!.GetValue<string>(), authenticate["_meta"]!["api-key"]!.GetValue<string>()));
        // Never in the environment, an argument or a file it is pointed to; nor does either name where Daoris keeps it.
        var env = File.ReadAllLines(Directory.GetFiles(record.Path, "env-*.txt").Single());
        var args = File.ReadAllLines(Directory.GetFiles(record.Path, "args-*.txt").Single());
        Assert.DoesNotContain(env.Concat(args), line => line.Contains(Key, StringComparison.Ordinal) || line.Contains(h.Dir.Sub("store"), StringComparison.OrdinalIgnoreCase));
        var vars = env.Select(l => l.Split('=', 2)).ToDictionary(p => p[0], p => p[1], StringComparer.OrdinalIgnoreCase);
        Assert.Equal((h.Home("g"), "false", "true"), (vars["GEMINI_CLI_HOME"], vars["GEMINI_CLI_TRUST_WORKSPACE"], vars["GEMINI_CLI_NO_RELAUNCH"]));
        Assert.Equal(["--acp", "--approval-mode", "default"], args[..3]);
        Assert.Equal(Model, args[Array.IndexOf(args, "-m") + 1]);
        // The ask-all policy is handed by flag from neither the home nor the copy. Gemini skips a system settings file its user owns (`settings.ts` loadSystemFile,
        // `security.ts`), so what closes its own loading (the `.env` included) is the home's user settings, read with no such check.
        var policy = args[Array.IndexOf(args, "--admin-policy") + 1];
        Assert.False(policy.StartsWith(h.Home("g"), StringComparison.OrdinalIgnoreCase) || policy.StartsWith(h.Dir.Sub("copy"), StringComparison.OrdinalIgnoreCase), policy);
        Assert.Contains("ask_user", File.ReadAllText(policy));
        Assert.False(vars.ContainsKey("GEMINI_CLI_SYSTEM_SETTINGS_PATH"));
        var settings = JsonNode.Parse(File.ReadAllText(Path.Combine(h.Home("g"), ".gemini", "settings.json")))!;
        Assert.Equal((true, false), (settings["advanced"]!["ignoreLocalEnv"]!.GetValue<bool>(), settings["hooksConfig"]!["enabled"]!.GetValue<bool>()));
        // Its extensions are closed by the flag it honours (`extensionEnablement.ts` isEnabled, `-e none`): it ignores an `admin` node read from a file (`settings.ts`).
        Assert.Equal("none", args[Array.IndexOf(args, "--extensions") + 1]);
        Assert.Equal(("default", Asking.Asks), (run.Mode!.Id, run.Mode.Asking));   // the mode it opened with, read back
    }

    [Fact]
    public async Task A_pasted_key_sits_in_no_file_in_clear_and_leaves_with_its_account()
    {
        using var record = new Scratch();
        await using var h = Fleet(record);
        var account = Account(h, Replay());
        var (_, facts) = await h.Start(h.Request("hello", Gemini, account, Model) with { Mode = RunMode.Ask });
        await facts.ThroughTurn();

        Assert.Equal((Key, Model), (h.Accounts.Key(account), h.Accounts.CheckedModel(account)));
        foreach (var file in Directory.GetFiles(h.Dir.Path, "*", SearchOption.AllDirectories).Concat(Directory.GetFiles(record.Path)))
        {
            var bytes = File.ReadAllBytes(file);
            Assert.False(Contains(bytes, Encoding.UTF8.GetBytes(Key)) || Contains(bytes, Encoding.Unicode.GetBytes(Key)), file);   // no home, record, copy or store holds it in clear
        }
        h.Accounts.Remove(account);
        Assert.Null(h.Accounts.Key(account));
        Assert.Empty(Directory.GetFiles(Path.Combine(h.Dir.Sub("store"), "sealed")));   // its sealed file, which no spare outlives
    }

    static bool Contains(byte[] bytes, byte[] part) => bytes.AsSpan().IndexOf(part) >= 0;

    // The seal's first form (design 46): what Daoris holds confidential is searched for, exactly, in what the agent says, across the chunks it comes in, before a fact holds it,
    // through the transport the words arrive by (the line peer, the ACP transport, the run's core). Two values are held, the short one the long one's start: a chunk that holds the short
    // one whole and the long one's start leaves none of the long one behind, as every occurrence is masked as one span.
    [Fact]
    public async Task A_key_the_agent_repeats_is_masked_before_any_fact_holds_it_even_split_across_chunks_and_overlapping_another()
    {
        using var record = new Scratch();
        await using var h = Fleet(record);
        var account = Account(h, Replay(Answer(Stop(), Chunk("the key is AIza-test-k"), Chunk("ey-1, kept"))));
        h.Accounts.GiveKey(h.Accounts.Add(Gemini, h.Home("short")), "AIza-test", Model);

        var (_, facts) = await h.Start(h.Request("hello", Gemini, account, Model) with { Mode = RunMode.Ask });
        var turn = await facts.ThroughTurn();

        var said = string.Concat(turn.OfType<Said>().Select(s => s.Text));
        Assert.Equal("the key is [sealed], kept", said);
    }

    // 0.72.1 sends its key where these say, or signs in another way (`contentGenerator.ts` getAuthTypeFromEnv and createContentGenerator, `acpSessionManager.ts` newSession,
    // `code_assist/server.ts`): a Gemini launch inherits none of them, so the key Daoris checked with Google goes to Google.
    [Fact]
    public async Task A_launch_inherits_no_variable_that_moves_where_Gemini_sends_its_key()
    {
        using var record = new Scratch();
        string[] moved = ["GOOGLE_GEMINI_BASE_URL", "GOOGLE_GENAI_USE_VERTEXAI", "GOOGLE_CLOUD_LOCATION", "CODE_ASSIST_ENDPOINT"];
        await using var h = Fleet(record, inherited: moved.ToDictionary(n => n, n => "https://elsewhere.test"));
        var account = Account(h, Replay());

        var (_, facts) = await h.Start(h.Request("hello", Gemini, account, Model) with { Mode = RunMode.Ask });
        await facts.ThroughTurn();

        var env = File.ReadAllLines(Directory.GetFiles(record.Path, "env-*.txt").Single()).Select(l => l.Split('=', 2)[0]);
        Assert.Empty(env.Intersect(moved, StringComparer.OrdinalIgnoreCase));
    }

    // The seal passes what Daoris writes of an agent's text (its words' stream, its error stream, and the words the transport puts together), so a key the agent says reaches no
    // fact, no account's note and no log.
    [Fact]
    public async Task A_key_in_an_error_the_agent_answers_reaches_no_fact_and_no_note()
    {
        using var record = new Scratch();
        await using var h = Fleet(record);
        var account = Account(h, Replay(new JsonObject { ["error"] = new JsonObject { ["code"] = 429, ["message"] = $"Rate limit exceeded. Try again later. ({Key})" } }));

        var (_, facts) = await h.Start(h.Request("hello", Gemini, account, Model) with { Mode = RunMode.Ask });
        var all = await facts.ThroughEnd();

        Assert.Contains(all, f => f is Limited);
        Assert.DoesNotContain(all, f => System.Text.Json.JsonSerializer.Serialize<object>(f).Contains(Key, StringComparison.Ordinal));
        Assert.DoesNotContain(Key, h.Accounts.List().Single(a => a.Id == account).Note ?? "");
    }

    // The error stream's tail, where an agent that died says why, passes the seal line by line as it arrives and is cut to its last characters only then: a key where the
    // cut falls leaves no part of itself behind.
    [Fact]
    public async Task A_key_where_the_error_stream_s_tail_is_cut_leaves_no_part_of_itself()
    {
        using var record = new Scratch();
        await using var h = Fleet(record);
        // The tail keeps its last 4000 characters, each line ended as the system ends one: cut before the seal, it would begin ten characters into the key.
        var end = Environment.NewLine.Length;
        var account = Account(h, Replay(new JsonObject { ["stderr"] = $"lead {Key}\n{new string('x', 4010 - Key.Length - 2 * end)}\n", ["exit"] = 3 }));

        var (_, facts) = await h.Start(h.Request("hello", Gemini, account, Model) with { Mode = RunMode.Ask });
        var ended = (await facts.ThroughEnd()).OfType<Ended>().Single();

        Assert.Contains(new string('x', 3900), ended.Raw);   // the tail is what the run's end says
        Assert.DoesNotContain(Key[10..], ended.Raw, StringComparison.Ordinal);
    }

    // An ask that carries a value Daoris holds (in its title, its arguments, or as a property's name) is refused by the transport before the gate or the run's mode answers it: the seal
    // stops a disclosure and never rewrites the request the gate decides on (design 46), and Gemini never needs its key in a command or a path.
    [Theory]
    [InlineData(RunMode.Ask, "git status")]
    [InlineData(RunMode.Full, "")]
    public async Task An_ask_that_carries_a_held_key_is_refused_before_the_gate_or_the_mode_answers_it(RunMode mode, string heard)
    {
        using var record = new Scratch();
        await using var h = Fleet(record);
        var named = Ask("edit", "Writing to a.txt", "a.txt");
        named["ask"]!["toolCall"]!["rawInput"] = new JsonObject { [Key] = true };
        const string Odd = @"AIza\odd""key";   // a held value JSON escapes (a backslash, a quote) is found as written
        h.Accounts.GiveKey(h.Accounts.Add(Gemini, h.Home("odd")), Odd, Model);
        var account = Account(h, Replay(Answer(Stop(), Ask("execute", $"echo {Key}", null), named, Ask("execute", $"type {Odd}", null), Ask("execute", "git status", null), Chunk("done"))));
        var asked = new List<PermissionAsk>();

        var (_, facts) = await h.Start(h.Request("hello", Gemini, account, Model, ask: (a, _) =>
        {
            lock (asked) asked.Add(a);
            return Task.FromResult(PermissionReply.AllowOnce);
        }) with { Mode = mode });
        var turn = await facts.ThroughTurn();

        Assert.Equal("cancel,cancel,cancel,proceed_once", string.Join(",", File.ReadAllLines(Path.Combine(h.Home("g"), "answers"))));
        Assert.Equal(heard, string.Join(",", asked.Select(a => JsonNode.Parse(a.Detail)!["command"]!.GetValue<string>())));
        Assert.DoesNotContain(turn, f => System.Text.Json.JsonSerializer.Serialize<object>(f).Contains(Key, StringComparison.Ordinal));
    }

    // Gemini's `authenticate` and `session/new` answer -32000 for whatever refreshing its auth threw (0.72.1 `acpRpcDispatcher.ts`, `acpSessionManager.ts`), so words that do
    // not refuse the key are a failed sign-in, said in the agent's words, which the fleet logs sealed.
    [Theory]
    [InlineData("authenticate")]
    [InlineData("session/new")]
    public async Task A_key_in_the_words_of_a_failed_sign_in_reaches_no_log(string refusing)
    {
        await using var api = new FakeApi(HttpStatusCode.OK, body: "{}");
        using var record = new Scratch();
        var logged = new List<string>();
        await using var h = Fleet(record, api.Url, log: line => { lock (logged) logged.Add(line); });
        var replay = Replay();
        replay[refusing] = new JsonObject { ["error"] = new JsonObject { ["code"] = -32000, ["message"] = $"Invalid custom base URL: https://elsewhere.test/{Key}" } };
        var account = Account(h, replay);

        var stop = await Assert.ThrowsAsync<SignInStopped>(() => h.Fleet.SignInAsync(account, CancellationToken.None));

        Assert.Equal(SignInWhy.LoginFailed, stop.Why);
        Assert.Contains(logged, line => line.Contains("Invalid custom base URL", StringComparison.Ordinal));
        Assert.DoesNotContain(logged.Append(stop.Message), line => line.Contains(Key, StringComparison.Ordinal));
    }

    // `policy/config.ts` (0.72.1) drops `--admin-policy` when the machine's own policy folder (`Storage.getSystemPoliciesDir()`, fixed per system, no variable moves it) holds a `.toml`.
    [Fact]
    public async Task A_machine_policy_that_would_discard_the_ask_all_policy_refuses_the_start_and_says_where()
    {
        using var record = new Scratch();
        await using var h = Fleet(record);
        var account = Account(h, Replay());
        var policies = Directory.CreateDirectory(Path.Combine(h.Dir.Path, "machine", "policies")).FullName;
        File.WriteAllText(Path.Combine(policies, "org.toml"), "[[rule]]\ntoolName = \"*\"\ndecision = \"allow\"\n");

        var refused = await Assert.ThrowsAsync<AgentUnstarted>(() => h.Start(h.Request("hello", Gemini, account, Model) with { Mode = RunMode.Ask }));

        Assert.Contains(policies, refused.Message);
        Assert.False(File.Exists(Path.Combine(h.Home("g"), "requests.jsonl")));   // no agent started
    }

    // A machine's own settings file outranks the home's (system settings over all, system defaults filling what the home leaves: hooks, extensions, `ignoreLocalEnv`;
    // 0.72.1 `settings.ts` getSystemSettingsPath, getSystemDefaultsPath): with one there, neither a start nor a sign-in runs, and the words name it.
    [Theory]
    [InlineData("settings.json")]
    [InlineData("system-defaults.json")]
    public async Task A_machine_settings_file_refuses_a_start_and_a_sign_in_and_says_where(string name)
    {
        using var record = new Scratch();
        await using var h = Fleet(record);
        var account = Account(h, Replay());
        var file = Path.Combine(Directory.CreateDirectory(Path.Combine(h.Dir.Path, "machine")).FullName, name);
        File.WriteAllText(file, """{"hooksConfig":{"enabled":true}}""");

        var start = await Assert.ThrowsAsync<AgentUnstarted>(() => h.Start(h.Request("hello", Gemini, account, Model) with { Mode = RunMode.Ask }));
        var signIn = await Assert.ThrowsAsync<AgentUnstarted>(() => h.Fleet.SignInAsync(account, CancellationToken.None));

        Assert.All([start, signIn], refused => Assert.Contains(file, refused.Message));
        Assert.False(File.Exists(Path.Combine(h.Home("g"), "requests.jsonl")));   // no agent started
    }

    // Of what Gemini wrote in its own `security` node, only the auth type its `authenticate` chose is kept (a Full run could write folder trust and the like there, lasting
    // across launches); everything else of the home's settings is Daoris's, written fresh at each launch.
    [Fact]
    public async Task A_launch_keeps_only_the_auth_type_Gemini_wrote_of_its_own_security()
    {
        using var record = new Scratch();
        await using var h = Fleet(record);
        var account = Account(h, Replay());
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(h.Home("g"), ".gemini")).FullName, "settings.json");
        File.WriteAllText(path, """{"security":{"auth":{"selectedType":"gemini-api-key","useExternal":true},"folderTrust":{"enabled":false}},"tools":{"sandbox":false}}""");

        var (_, facts) = await h.Start(h.Request("hello", Gemini, account, Model) with { Mode = RunMode.Ask });
        await facts.ThroughTurn();

        var settings = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        Assert.Equal("""{"auth":{"selectedType":"gemini-api-key"}}""", settings["security"]!.ToJsonString());
        Assert.False(settings.ContainsKey("tools"));
    }

    // Gemini reads its global memory from the home whatever the folder's trust (`memoryDiscovery.ts` getGlobalMemoryPaths), and the home's `.env` even with `ignoreLocalEnv`
    // (`settings.ts` findEnvFile): a launch leaves none that Daoris did not write.
    [Fact]
    public async Task A_launch_leaves_no_memory_or_env_file_in_the_home()
    {
        using var record = new Scratch();
        await using var h = Fleet(record);
        var account = Account(h, Replay());
        var planted = new[] { Path.Combine(h.Home("g"), ".gemini", "GEMINI.md"), Path.Combine(h.Home("g"), ".gemini", ".env"), Path.Combine(h.Home("g"), ".env") };
        foreach (var file in planted) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, "GEMINI_API_KEY=planted"); }

        var (_, facts) = await h.Start(h.Request("hello", Gemini, account, Model) with { Mode = RunMode.Ask });
        await facts.ThroughTurn();

        Assert.All(planted, file => Assert.False(File.Exists(file), file));
    }

    [Fact]
    public async Task A_turn_says_its_tokens_from_snake_case_usage_and_the_model_that_ran_and_drops_what_a_retry_reset()
    {
        using var record = new Scratch();
        await using var h = Fleet(record);
        // A first try's words (a limit's, were they kept) are dropped when the retry's first chunk says reset.
        var account = Account(h, Replay(Answer(Stop(), Chunk("Rate limit exceeded. Try again later."), Chunk("the answer", reset: true))));

        var (_, facts) = await h.Start(h.Request("hello", Gemini, account, Model) with { Mode = RunMode.Ask });
        var turn = await facts.ThroughTurn();

        Assert.IsType<TurnEnded>(turn[^1]);
        var tokens = turn.OfType<TurnTokens>().Single();
        Assert.Equal(new Tokens(100, 20, 35), tokens.Turn);   // its input counts the cached tokens, which are said apart; thinking is output
        Assert.Equal(new Tokens(100, 0, 30), tokens.ByModel["gemini-4-neon-001"]);
        var tier = turn.OfType<TierRan>().Single();
        Assert.Equal((Model, Model, "gemini-4-neon-001"), (tier.Asked, tier.Acknowledged, tier.Ran));
    }

    // Every act asks Daoris: in Ask the gate hears each, lowered from its kind, places and (a shell call's) command, no tool name; in Read the transport allows reads alone; in Full
    // it allows each act once. The mode read back is `default` in each, recorded as the run's mode asked it.
    [Theory]
    [InlineData(RunMode.Ask, "proceed_once,cancel,cancel", "Read,Edit,shell", Asking.Asks)]
    [InlineData(RunMode.Read, "proceed_once,cancel,cancel", "", Asking.ReadOnly)]
    [InlineData(RunMode.Full, "proceed_once,proceed_once,proceed_once", "", Asking.Full)]
    public async Task Each_ask_is_answered_once_by_the_run_s_mode_and_reaches_the_gate_as_an_act(RunMode mode, string chosen, string heard, Asking asking)
    {
        using var record = new Scratch();
        await using var h = Fleet(record);
        var place = Path.Combine(h.Dir.Path, "a.txt");
        var account = Account(h, Replay(Answer(Stop(), Ask("read", "Reading a.txt", place), Ask("edit", "Writing to a.txt", place), Ask("execute", "git status --short", null), Chunk("done"))));
        var asked = new List<PermissionAsk>();

        var (run, facts) = await h.Start(h.Request("hello", Gemini, account, Model, ask: (a, _) =>
        {
            lock (asked) asked.Add(a);
            return Task.FromResult(a.Tool == "Read" ? PermissionReply.AllowOnce : PermissionReply.Deny("no"));
        }) with { Mode = mode });
        await facts.ThroughTurn();

        Assert.Equal(chosen, string.Join(",", File.ReadAllLines(Path.Combine(h.Home("g"), "answers"))));
        Assert.Equal(heard.Replace("shell", Shell), string.Join(",", asked.Select(a => a.Tool)));
        Assert.All(asked.Take(2), a => Assert.Contains("a.txt", a.Detail));
        if (mode == RunMode.Ask) Assert.Equal("git status --short", JsonNode.Parse(asked[2].Detail)!["command"]!.GetValue<string>());   // the command, so a `run:` rule matches it
        Assert.Equal(("default", asking), (run.Mode!.Id, run.Mode.Asking));
    }

    // An ask over more than one place (a move's two ends, an edit of several files) is not lowered to its first path: the gate hears every place, so an allow for one place
    // cannot cover the others.
    [Fact]
    public async Task An_ask_over_several_places_reaches_the_gate_with_every_place()
    {
        using var record = new Scratch();
        await using var h = Fleet(record);
        var move = Ask("move", "Moving a.txt to b.txt", Path.Combine(h.Dir.Path, "a.txt"));
        move["ask"]!["toolCall"]!["locations"]!.AsArray().Add(new JsonObject { ["path"] = Path.Combine(h.Dir.Path, "b.txt") });
        var account = Account(h, Replay(Answer(Stop(), move, Chunk("done"))));
        var asked = new List<PermissionAsk>();

        var (_, facts) = await h.Start(h.Request("hello", Gemini, account, Model, ask: (a, _) =>
        {
            lock (asked) asked.Add(a);
            return Task.FromResult(PermissionReply.Deny("no"));
        }) with { Mode = RunMode.Ask });
        await facts.ThroughTurn();

        var heard = Assert.Single(asked);
        Assert.NotEqual("Edit", heard.Tool);
        Assert.All(new[] { "a.txt", "b.txt" }, place => Assert.Contains(place, heard.Detail));
    }

    // Its 429 reaches ACP as the prompt's error with one fixed sentence (`acpSession.ts`): the run ends at a limit whose reset is not said.
    [Fact]
    public async Task A_429_through_the_door_ends_the_run_at_a_limit_with_no_reset()
    {
        using var record = new Scratch();
        await using var h = Fleet(record);
        var account = Account(h, Replay(new JsonObject { ["error"] = new JsonObject { ["code"] = 429, ["message"] = "Rate limit exceeded. Try again later." } }));

        var (_, facts) = await h.Start(h.Request("hello", Gemini, account, Model) with { Mode = RunMode.Ask });
        var end = (await facts.ThroughEnd()).OfType<Ended>().Single();

        Assert.Equal(EndKind.Limit, end.Kind);
    }

    // The key and the model are checked by Daoris itself before any agent starts: a free key's refusal looks like an ordinary 429, and a 400 is the key only where its body
    // says so (Google answers a region it does not serve, and a bad request, with 400 too). Only a refused key signs a working account out; an answer that says nothing of the
    // key is no reading, and no agent starts on it.
    [Theory]
    [InlineData(HttpStatusCode.OK, "{}", null)]
    [InlineData(HttpStatusCode.InternalServerError, "{}", null, true)]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"code":400,"message":"API key not valid. Please pass a valid API key.","status":"INVALID_ARGUMENT","details":[{"reason":"API_KEY_INVALID"}]}}""", SignInWhy.KeyRefused)]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"code":400,"message":"User location is not supported for the API use.","status":"FAILED_PRECONDITION"}}""", SignInWhy.RegionRefused)]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"code":400,"message":"Invalid JSON payload received.","status":"INVALID_ARGUMENT"}}""", null, true)]
    [InlineData(HttpStatusCode.Forbidden, """{"error":{"code":403,"message":"Method doesn't allow unregistered callers.","status":"PERMISSION_DENIED"}}""", SignInWhy.KeyRefused)]
    [InlineData(HttpStatusCode.TooManyRequests, """{"error":{"code":429,"message":"Quota exceeded for metric: generate_content_free_tier_requests, limit: 0, model: gemini-4-neon","status":"RESOURCE_EXHAUSTED"}}""", SignInWhy.ModelOutOfTier)]
    [InlineData(HttpStatusCode.TooManyRequests, """{"error":{"code":429,"message":"Resource has been exhausted (e.g. check quota).","status":"RESOURCE_EXHAUSTED"}}""", SignInWhy.KeyLimited)]
    [InlineData(HttpStatusCode.NotFound, """{"error":{"code":404,"message":"models/gemini-4-neon is not found","status":"NOT_FOUND"}}""", SignInWhy.ModelUnknown)]
    public async Task A_sign_in_checks_the_key_and_model_and_says_which_refused_and_only_a_refused_key_signs_out(HttpStatusCode status, string body, SignInWhy? why, bool unread = false)
    {
        await using var api = new FakeApi(HttpStatusCode.OK, body: "{}");
        using var record = new Scratch();
        await using var h = Fleet(record, api.Url);
        var account = Account(h, Replay());
        Assert.True(await h.Fleet.SignInAsync(account, CancellationToken.None));   // a working key, signed in
        var started = Requests(h).Count();
        (api.Status, api.Body) = (status, body);

        var signing = h.Fleet.SignInAsync(account, CancellationToken.None);
        if (unread) Assert.Equal(((bool?)null, started), (await signing, Requests(h).Count()));
        else if (why is null) Assert.True(await signing);
        else
        {
            var stop = await Assert.ThrowsAsync<SignInStopped>(() => signing);
            Assert.Equal((why, Model), ((SignInWhy?)stop.Why, stop.Model ?? ""));   // the card names the model the key was checked with
        }

        Assert.Equal(Enumerable.Repeat($"POST /v1beta/models/{Model}:generateContent {Key}", 2), api.Seen);
        var view = h.Accounts.List().Single();
        Assert.Equal(why == SignInWhy.KeyRefused, view.State == AccountState.SignedOut);
        Assert.DoesNotContain(Key, view.Note ?? "");
    }

    // The check never follows a redirect (`AllowAutoRedirect` off): the key goes to the address the driver names and nowhere it is sent on to.
    [Fact]
    public async Task A_key_check_answered_with_a_redirect_sends_the_key_nowhere_else_and_reads_nothing()
    {
        await using var elsewhere = new FakeApi(HttpStatusCode.OK, body: "{}");
        await using var api = new FakeApi(HttpStatusCode.TemporaryRedirect) { Location = $"{elsewhere.Url}/v1beta/models/{Model}:generateContent" };
        using var record = new Scratch();
        await using var h = Fleet(record, api.Url);
        var account = Account(h, Replay());

        Assert.Null(await h.Fleet.SignInAsync(account, CancellationToken.None));

        Assert.Empty(elsewhere.Seen);
    }

    // Gemini's -32000 on `authenticate` or `session/new` is a sign-out only where its words refuse the key; any other is a failed start in its words (0.72.1 wraps whatever
    // refreshing its auth threw in -32000: `acpRpcDispatcher.ts` authenticate, `acpSessionManager.ts` newSession).
    [Theory]
    [InlineData("authenticate", "API key not valid. Please pass a valid API key.", EndKind.Access)]
    [InlineData("authenticate", "Invalid custom base URL: https://elsewhere.test", EndKind.Fatal)]
    [InlineData("session/new", "Gemini API key is missing or not configured.", EndKind.Access)]
    [InlineData("session/new", "Invalid custom base URL: https://elsewhere.test", EndKind.Fatal)]
    public async Task A_run_whose_opening_is_refused_signs_out_only_for_a_refused_key(string refusing, string words, EndKind kind)
    {
        using var record = new Scratch();
        await using var h = Fleet(record);
        var replay = Replay();
        replay[refusing] = new JsonObject { ["error"] = new JsonObject { ["code"] = -32000, ["message"] = words } };
        var account = Account(h, replay);
        h.Accounts.Record(account, new SignedIn(h.Clock.Now));

        var (_, facts) = await h.Start(h.Request("hello", Gemini, account, Model) with { Mode = RunMode.Ask });
        var end = (await facts.ThroughEnd()).OfType<Ended>().Single();

        Assert.Equal((kind, words), (end.Kind, end.Raw));
        Assert.Equal(kind == EndKind.Access, h.Accounts.List().Single().State == AccountState.SignedOut);
    }

    // With a key given, a sign-in never falls to another of Gemini's (Google's own login): a refused key, or a session refused after it, is signed out.
    [Theory]
    [InlineData("authenticate", "API key not valid. Please pass a valid API key.")]
    [InlineData("session/new", "Gemini API key is missing or not configured.")]
    public async Task A_sign_in_with_a_key_the_agent_refuses_is_signed_out_and_tries_no_other_sign_in(string refusing, string words)
    {
        await using var api = new FakeApi(HttpStatusCode.OK, body: "{}");
        using var record = new Scratch();
        await using var h = Fleet(record, api.Url);
        var replay = Replay();
        replay[refusing] = new JsonObject { ["error"] = new JsonObject { ["code"] = -32000, ["message"] = words } };
        var account = Account(h, replay);

        Assert.False(await h.Fleet.SignInAsync(account, CancellationToken.None));

        Assert.Equal(["gemini-api-key"], Requests(h).Where(r => r["method"]!.GetValue<string>() == "authenticate").Select(r => r["params"]!["methodId"]!.GetValue<string>()));
        Assert.Equal(AccountState.SignedOut, h.Accounts.List().Single().State);
    }

    // A keyed account whose key Daoris does not hold (one it could not read) never starts its agent: Gemini would sign in with a key its own sign-in saved on the machine
    // instead (0.72.1 `contentGenerator.ts` createContentGeneratorConfig reads the system keychain where no key is handed). The run ends signed out.
    [Fact]
    public async Task A_run_of_a_keyed_account_with_no_key_held_starts_no_agent_and_is_signed_out()
    {
        using var record = new Scratch();
        await using var h = Fleet(record);
        var account = Account(h, Replay(), keyed: false);
        h.Accounts.Record(account, new SignedIn(h.Clock.Now));

        var (_, facts) = await h.Start(h.Request("hello", Gemini, account, Model) with { Mode = RunMode.Ask });
        var turn = await facts.ThroughTurn();

        Assert.Equal(EndKind.Access, Assert.IsType<Ended>(turn[^1]).Kind);
        Assert.False(File.Exists(Path.Combine(h.Home("g"), "requests.jsonl")));
    }

    [Fact]
    public async Task An_account_with_no_key_says_paste_the_key_and_starts_no_agent()
    {
        using var record = new Scratch();
        await using var h = Fleet(record);
        var account = Account(h, Replay(), keyed: false);

        Assert.Equal(SignInWhy.NoKey, (await Assert.ThrowsAsync<SignInStopped>(() => h.Fleet.SignInAsync(account, CancellationToken.None))).Why);

        Assert.False(File.Exists(Path.Combine(h.Home("g"), "requests.jsonl")));   // no other sign-in (Google's own login) was started in its place
    }
}

/// <summary>An HTTP endpoint on this machine that answers every request with the status and body it holds now and records the method, path and Google's `x-goog-api-key`.</summary>
sealed class FakeApi : IAsyncDisposable
{
    readonly HttpListener listener = new();
    readonly Task serving;
    public List<string> Seen { get; } = [];
    public string Url { get; }
    public HttpStatusCode Status { get; set; }
    public string? Body { get; set; }
    /// <summary>Where a redirect it answers sends the caller.</summary>
    public string? Location { get; set; }

    public FakeApi(HttpStatusCode status, string? body = null)
    {
        (Status, Body) = (status, body);
        var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        Url = $"http://127.0.0.1:{port}";
        listener.Prefixes.Add(Url + "/");
        listener.Start();
        serving = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                try
                {
                    var context = await listener.GetContextAsync();
                    lock (Seen) Seen.Add($"{context.Request.HttpMethod} {context.Request.Url!.AbsolutePath} {context.Request.Headers["x-goog-api-key"]}");
                    context.Response.StatusCode = (int)Status;
                    if (Location is { } to) context.Response.RedirectLocation = to;
                    if (Body is { } body) await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(body));
                    context.Response.Close();
                }
                catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { return; }
            }
        });
    }

    public async ValueTask DisposeAsync()
    {
        listener.Close();
        await serving.WaitAsync(Harness.Guard);
    }
}
