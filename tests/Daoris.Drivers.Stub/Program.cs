using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

// A stand-in agent for tests. `acp` (the default, as an account of Claude launched in its place has no argument) speaks the agent side of the Agent Client Protocol; `usage` answers the way an
// agent's usage read does; `app-server` answers Codex's (initialize, `account/read` with the body `account-read.json` holds, else someone signed in, and the rate-limit read on a plus plan; its login is `Login`), or plays a script of the server's side where `app-server-script.jsonl` is in the home (`Script`); `idle` is a child that outlives a turn. Its state lives in DAORIS_STUB_HOME (else CLAUDE_CONFIG_DIR):
// conversations/<id> counts turns, `signed-out` makes session/new refuse for want of authentication until `authenticate` runs (it
// records the method it was given in `authenticated`, and waits first while `login-hold` exists; it refuses with the auth code while `login-refused` exists and with another while `login-crashed` does; `stub:internal` refuses a prompt with the auth code and other words; `stub:leak` writes a URL with userinfo to its error stream and dies), `usage.json` is what a usage read prints (each read is
// counted in `usage-reads`, and waits while `usage-hold` exists; it dies with code 3 and a line naming a path on its error stream while `usage-fails` exists) and `load-only`
// makes it offer session/load instead of session/resume, `reject-model` makes it refuse a model, `initialize.json` is what the
// client sent to initialize, and a call opened by `stub:calling` stays open until `release` exists. Each open reports the mode it runs in, as Claude does (`auto`
// until one is set), and `stub:mode <id>` on a line of a prompt reports another first (it asks as before). A prompt holding `stub:<cue>`
// makes it limit, sign out, answer as overloaded (`overloaded`), refuse, crash, ask permission (`allowkeys`, or `stub:ask <tool> <raw input>` on each line), say the words after `stub:say ` to the end of their line (`stub:echo` says the whole prompt), build (`stub:build <file> <text>`
// on a line: writes the file in its working directory and commits it on the current branch), start a
// child (which holds a file open until it dies), go silent after speaking, hold a call open, answer only once `release` exists (`hold`), wait for a cancel, or end its turn and exit once it has answered (`gone`). Named as
// Claude's program it answers Claude's usage read with `claude-usage.json`.
// A crash says what it was on one line, so a run that ended Fatal names its cause where a test reads it.
AppDomain.CurrentDomain.UnhandledException += (_, e) => { Console.Error.WriteLine($"stub crashed: {(e.ExceptionObject as Exception)?.Message} ({e.ExceptionObject.GetType().Name})"); Environment.Exit(70); };
// One line is one write: the console's own writer cuts a long line into 256-character writes, and a reader taking a line the stub wrote in pieces has stalled on the later pieces until the stub ended.
Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false), 1 << 16) { AutoFlush = true });
Console.InputEncoding = new UTF8Encoding(false);
var home = Environment.GetEnvironmentVariable("DAORIS_STUB_HOME") ?? Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? Environment.GetEnvironmentVariable("CODEX_HOME")
    ?? Environment.GetEnvironmentVariable("GEMINI_CLI_HOME") ?? Directory.GetCurrentDirectory();
Directory.CreateDirectory(Path.Combine(home, "conversations"));
// The `-c key=value` settings before the command, as Codex's own CLI takes them; the transport's app-server keeps them, one per line, in `app-server-settings`.
var settings = new List<string>();
for (; args.Length >= 2 && args[0] == "-c"; args = args[2..]) settings.Add(args[1]);

if (args.FirstOrDefault() is null or "acp" or "usage") Credentials.Refresh(home);
switch (args.FirstOrDefault() ?? "acp")
{
    case "acp": return Acp.Run(home);
    case "--acp": return Acp.Run(home, args);   // started as Gemini CLI is: its answers are the `replay.json` a test writes in the home, shaped as Gemini CLI 0.72.1 answers
    case "usage":
        Shared.Append(Path.Combine(home, "usage-reads"), "read\n");
        while (File.Exists(Path.Combine(home, "usage-hold"))) Thread.Sleep(20);
        if (File.Exists(Path.Combine(home, "usage-empties"))) Credentials.Write(home, "", "", 0);
        if (File.Exists(Path.Combine(home, "usage-fails")))   // dies with its reason on the error stream, a machine path in it
        {
            Console.Error.WriteLine("boom sk-ant-api03-ABCDEFGHIJKLMNOPQRSTUV0123456789 https://user:pw@example.invalid/x cannot open " + Path.Combine(home, "secret place", "x.json"));
            return 3;
        }
        var file = Path.Combine(home, "usage.json");
        Console.WriteLine(File.Exists(file) ? Shared.Read(file).ReplaceLineEndings("") : "{\"windows\":[{\"lengthMinutes\":300,\"used\":0.25,\"resetsAt\":null}]}");
        return 0;
    case "app-server":
        if ((Environment.GetEnvironmentVariable("CODEX_HOME") ?? Environment.GetEnvironmentVariable("DAORIS_STUB_HOME")) is null) { Console.Error.WriteLine("no CODEX_HOME"); return 2; }   // never its working folder: a test sees which home it was given
        var first = Console.In.ReadLine();   // the transport declares experimentalApi, the usage read does not: only the transport takes the script
        if (first?.Contains("experimentalApi") == true) Shared.Write(Path.Combine(home, "app-server-settings"), string.Join('\n', settings));
        if (first?.Contains("experimentalApi") == true && Script.Claim(home) is { } script) return Script.Play(home, script, first);
        string? late = null;   // an account read held back until the rate-limit read is answered, while `account-read-late` exists
        for (var line = first; line is not null; line = Console.In.ReadLine())
            if (JsonNode.Parse(line) is JsonObject { } call && call["id"] is { } id && call["method"]?.GetValue<string>() is { } method)
            {
                var said = Path.Combine(home, "account-read.json");
                var body = method switch
                {
                    "account/read" when File.Exists(Path.Combine(home, "account-read-fails")) => Login.Refused("account read failed"),
                    "account/read" when File.Exists(Path.Combine(home, "signed-out")) => new JsonObject { ["result"] = new JsonObject { ["account"] = null, ["requiresOpenaiAuth"] = true } },
                    "account/login/start" => Login.Start(home, call["params"]),
                    "account/login/cancel" => Login.Cancel(home, call["params"]),
                    "account/read" => File.Exists(said) ? JsonNode.Parse(Shared.Read(said))!.AsObject() : new JsonObject { ["result"] = new JsonObject { ["account"] = new JsonObject { ["type"] = "chatgpt", ["email"] = "someone@example.invalid", ["planType"] = "plus" }, ["requiresOpenaiAuth"] = false } },
                    "account/rateLimits/read" when File.Exists(Path.Combine(home, "rate-limits-fails")) => new JsonObject { ["error"] = new JsonObject { ["code"] = -32603, ["message"] = "rate limits failed" } },
                    "account/rateLimits/read" => new JsonObject { ["result"] = new JsonObject { ["rateLimits"] = new JsonObject { ["planType"] = "plus", ["primary"] = new JsonObject { ["usedPercent"] = 20, ["windowDurationMins"] = 300, ["resetsAt"] = 1796130000 } } } },
                    _ => new JsonObject { ["result"] = new JsonObject() },
                };
                body["id"] = id.DeepClone();
                if (method == "account/read" && File.Exists(Path.Combine(home, "account-read-late"))) { late = body.ToJsonString(); continue; }
                Console.WriteLine(body.ToJsonString());
                if (late is not null && method == "account/rateLimits/read") { Console.WriteLine(late); late = null; }
                if (method == "account/login/start" && body["result"]?["loginId"] is { } login) Login.Run(home, login.GetValue<string>());
            }
        return 0;
    case "login":
        // Test-only: the program an adapter's `terminal-auth` method names (Claude's `--cli auth login`): it says where to sign in as Claude's does (a hyperlink escape round the address),
        // records its arguments, waits while `login-hold` exists (the owner at the browser; a minute at most), and ends signed in.
        Shared.Write(Path.Combine(home, "login-args"), string.Join(' ', args.Skip(1)));
        Console.WriteLine("Opening browser to sign in...");
        Console.WriteLine("If the browser didn't open, visit:\n\u001b]8;;https://login.test/authorize?abc\u0007https://login.test/authorize?abc\u001b]8;;\u0007");
        Console.Write("Paste code here if prompted > ");
        for (var held = Stopwatch.StartNew(); File.Exists(Path.Combine(home, "login-hold")) && held.Elapsed < TimeSpan.FromMinutes(1);) Thread.Sleep(20);
        if (!File.Exists(Path.Combine(home, "login-refused"))) File.Delete(Path.Combine(home, "signed-out"));
        return 0;
    case "idle":
        using (new FileStream(args[1], FileMode.Create, FileAccess.ReadWrite, FileShare.None)) Thread.Sleep(Timeout.Infinite);
        return 0;
    case "--system-prompt-snapshot":
        // Test-only: Claude's usage read (`-p --input-format stream-json`, the stub named as Claude's program), answered with `claude-usage.json` as one line where it exists.
        var answer = Path.Combine(home, "claude-usage.json");
        if (!File.Exists(answer)) return 2;
        Console.In.ReadLine();
        Console.WriteLine(Shared.Read(answer).ReplaceLineEndings(""));
        return 0;
    default:
        Console.Error.WriteLine("usage: stub acp|usage|idle");
        return 2;
}

// Test-only: the server's side of one `codex app-server` conversation, played from `app-server-script.jsonl` in the home (the shape of Recordings/codex-app-server-*.jsonl: a `{dir, msg}` per line).
// The first app-server process to start takes the file (so the usage read that follows a turn answers as before); an `in` frame is sent as it is (a `stderr` one to the error stream, an `exit` one ends the process), and an `out` frame
// waits for the client's next line, which is kept in `app-server-received.jsonl`. When the script ends the process keeps reading, and keeping, until its input does. An `in` frame marked `asked`
// answers a thread's open as a server that honours what it was asked does: its result's sandbox, approvals and reviewer are those of the open the client last sent, in the reply's own shapes.
static class Script
{
    static readonly Dictionary<string, string> Sandboxes = new() { ["read-only"] = "readOnly", ["workspace-write"] = "workspaceWrite", ["danger-full-access"] = "dangerFullAccess" };

    static JsonNode Answered(JsonNode frame, string? asked)
    {
        var msg = frame["msg"]!.DeepClone();
        if (frame["asked"] is null || JsonNode.Parse(asked ?? "{}")?["params"] is not JsonObject p) return msg;
        var sandbox = p["sandbox"]?.GetValue<string>() ?? "";
        var box = new JsonObject { ["type"] = Sandboxes.GetValueOrDefault(sandbox, sandbox) };
        var stated = p["config"]?["sandbox_workspace_write"];   // workspace-write's fields as the open stated them, else Codex's own defaults
        if (sandbox == "workspace-write")
            (box["writableRoots"], box["excludeTmpdirEnvVar"], box["excludeSlashTmp"]) = (stated?["writable_roots"]?.DeepClone() ?? new JsonArray(), stated?["exclude_tmpdir_env_var"]?.DeepClone() ?? false, stated?["exclude_slash_tmp"]?.DeepClone() ?? false);
        if (sandbox != "danger-full-access") box["networkAccess"] = stated?["network_access"]?.DeepClone() ?? false;
        msg["result"]!["sandbox"] = box;
        msg["result"]!["approvalPolicy"] = p["approvalPolicy"]?.DeepClone();
        msg["result"]!["approvalsReviewer"] = p["approvalsReviewer"]?.DeepClone();
        return msg;
    }

    public static string[]? Claim(string home)
    {
        var file = Path.Combine(home, "app-server-script.jsonl");
        try { File.Move(file, file + ".played"); }
        catch (IOException) { return null; }   // none, or another process took it
        return File.ReadAllLines(file + ".played");
    }

    public static int Play(string home, string[] frames, string? first)
    {
        var received = Path.Combine(home, "app-server-received.jsonl");
        string? last = null;
        foreach (var frame in frames.Select(f => JsonNode.Parse(f)!))
            if (frame["dir"]!.GetValue<string>() != "in")
            {
                var line = first ?? Console.In.ReadLine();
                first = null;
                if (line is null) return 0;
                Shared.Append(received, line + "\n");
                last = line;
            }
            else if (frame["msg"]!["stderr"] is { } words) Console.Error.Write(words.GetValue<string>());
            else if (frame["msg"]!["exit"] is not null) return 0;   // the server ends here, its client having heard what came before
            else Console.WriteLine(Answered(frame, last).ToJsonString());
        for (string? rest; (rest = Console.In.ReadLine()) is not null;) Shared.Append(received, rest + "\n");
        return 0;
    }
}

// Test-only: the app-server's own login (`account/login/start`), in the schema's shapes, for an account `signed-out` names (its `account/read` says none). `chatgpt` answers a browser
// address (refused, as when its callback port is held, while `browser-refused` exists), `chatgptDeviceCode` an address and a one-time code (refused in the Codex binary's words where
// its server has it off, while `device-off` exists); each start's type is kept in `login-started`, and the process's id in `login-pid`. The login then waits while `login-hold` exists (a
// minute at most) or until `account/login/cancel` names it (kept in `login-cancelled`), ends the process while `login-die` exists, says another login's end first while `login-stray` does,
// and says `account/login/completed`: refused while `login-refused` exists, else signed in. `account-read-fails` makes every `account/read` an error.
static class Login
{
    static readonly ManualResetEventSlim cancelled = new();

    public static JsonObject Start(string home, JsonNode? p)
    {
        var type = p?["type"]?.GetValue<string>() ?? "";
        Shared.Append(Path.Combine(home, "login-started"), type + "\n");
        Shared.Write(Path.Combine(home, "login-pid"), Environment.ProcessId.ToString());
        if (type == "chatgpt" && File.Exists(Path.Combine(home, "browser-refused"))) return Refused("failed to start login server: Port 127.0.0.1:1455 is already in use");
        if (type == "chatgptDeviceCode" && File.Exists(Path.Combine(home, "device-off"))) return Refused("failed to request device code: device code login is not enabled for this Codex server. Use the browser login or verify the server URL.");
        return new JsonObject
        {
            ["result"] = type == "chatgpt" ? new JsonObject { ["type"] = type, ["loginId"] = "login-browser", ["authUrl"] = "https://auth.test/oauth/authorize?state=s" }
                : new JsonObject { ["type"] = type, ["loginId"] = "login-device", ["verificationUrl"] = "https://auth.test/codex/device", ["userCode"] = "WXYZ-9876" },
        };
    }

    public static void Run(string home, string login) => new Thread(() =>
    {
        for (var held = Stopwatch.StartNew(); File.Exists(Path.Combine(home, "login-hold")) && held.Elapsed < TimeSpan.FromMinutes(1) && !cancelled.Wait(20);) { }   // the cancel ends the wait at once
        if (File.Exists(Path.Combine(home, "login-die"))) Environment.Exit(3);
        var done = !cancelled.IsSet && !File.Exists(Path.Combine(home, "login-refused"));
        if (done) File.Delete(Path.Combine(home, "signed-out"));
        if (File.Exists(Path.Combine(home, "login-stray"))) Completed("another-login", false);
        Completed(login, done);
    }) { IsBackground = true }.Start();

    static void Completed(string login, bool done) =>
        Console.WriteLine(new JsonObject { ["method"] = "account/login/completed", ["params"] = new JsonObject { ["loginId"] = login, ["success"] = done, ["error"] = done ? null : "Login was not completed: access_denied" } }.ToJsonString());

    public static JsonObject Cancel(string home, JsonNode? p)
    {
        Shared.Write(Path.Combine(home, "login-cancelled"), p?["loginId"]?.GetValue<string>() ?? "");
        cancelled.Set();
        return new JsonObject { ["result"] = new JsonObject { ["status"] = "canceled" } };
    }

    public static JsonObject Refused(string words) => new() { ["error"] = new JsonObject { ["code"] = -32600, ["message"] = words } };
}

// The agents of one account share its folder, so two running at once (a builder and the holder asked beside it) meet in its files, as a real agent's own files are
// held in turn. A write here holds its file alone (so an append lands at the file's true end) and one that meets another's hold waits for it, bounded by time; a read shares every access.
static class Shared
{
    static readonly UTF8Encoding Utf8 = new(false);

    public static void Append(string path, string text) => Held(() => { using var s = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read); s.Write(Utf8.GetBytes(text)); });

    public static void Write(string path, string text) => Held(() => { using var s = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read); s.Write(Utf8.GetBytes(text)); });

    public static string Read(string path) => Held(() => { using var r = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Utf8); return r.ReadToEnd(); });

    public static void Move(string from, string to) => Held(() => File.Move(from, to, overwrite: true));

    static void Held(Action act) => Held(() => { act(); return 0; });

    static T Held<T>(Func<T> act)
    {
        for (var since = Stopwatch.StartNew(); ; Thread.Sleep(5))
            try { return act(); }
            catch (Exception e) when ((e is IOException and not FileNotFoundException and not DirectoryNotFoundException || e is UnauthorizedAccessException) && since.Elapsed < TimeSpan.FromSeconds(20)) { }
    }
}

// The stored sign-in is Claude's (.credentials.json, claudeAiOauth: accessToken, refreshToken, expiresAt in ms). A start or a read that finds it
// expired refreshes it, which takes a moment and spends the refresh token once: each refresh is counted in `refreshes`, and a second one on a
// spent token is refused and empties both tokens, as Claude's agent does. `usage-empties` makes a usage read empty the file, whatever its state.
static class Credentials
{
    public static void Refresh(string home)
    {
        var path = Path.Combine(home, ".credentials.json");
        if (!File.Exists(path) || JsonNode.Parse(Shared.Read(path))?["claudeAiOauth"] is not JsonObject oauth) return;
        var token = oauth["refreshToken"]?.GetValue<string>() ?? "";
        if (token == "" || (oauth["expiresAt"]?.GetValue<long>() ?? 0) > DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) return;
        Thread.Sleep(600);
        try { using (new FileStream(Path.Combine(home, "spent-" + Convert.ToHexString(Encoding.UTF8.GetBytes(token))), FileMode.CreateNew)) { } }
        catch (IOException) { Write(home, "", "", 0); return; }
        Shared.Append(Path.Combine(home, "refreshes"), "refresh\n");
        Write(home, "access-" + Guid.NewGuid().ToString("N"), "refresh-" + Guid.NewGuid().ToString("N"), DateTimeOffset.UtcNow.AddHours(8).ToUnixTimeMilliseconds());
    }

    public static void Write(string home, string access, string refresh, long expires)
    {
        var path = Path.Combine(home, ".credentials.json");
        var temp = path + ".tmp." + Guid.NewGuid().ToString("N")[..8];
        Shared.Write(temp, new JsonObject { ["claudeAiOauth"] = new JsonObject { ["accessToken"] = access, ["refreshToken"] = refresh, ["expiresAt"] = expires } }.ToJsonString());
        Shared.Move(temp, path);
    }
}

static class Acp
{
    static readonly string[] Models = ["stub-small", "stub-large"];
    static string home = "";
    static string model = Models[0];
    static string? accessMode;
    static string conversation = "";
    static string? toolServer;
    static int toolCalls;

    public static int Run(string homeFolder, string[]? argv = null)
    {
        home = homeFolder;
        // Where a test names a folder in STUB_RECORD, each agent writes its environment there and appends every prompt it is given, so a test can look in both.
        if (Environment.GetEnvironmentVariable("STUB_RECORD") is { Length: > 0 } record)
        {
            File.WriteAllLines(Path.Combine(record, $"env-{Environment.ProcessId}.txt"), Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>().Select(v => $"{v.Key}={v.Value}"));
            File.WriteAllLines(Path.Combine(record, $"args-{Environment.ProcessId}.txt"), argv ?? []);   // the arguments it was started with, one a line
        }
        while (Console.In.ReadLine() is { } line)
        {
            if (JsonNode.Parse(line) is not JsonObject message || message["method"]?.GetValue<string>() is not { } method) continue;
            var id = message["id"];
            var p = message["params"] as JsonObject ?? new JsonObject();
            // A key handed over the protocol is recorded only as the fact that it arrived (its hash), never the key: no file a test leaves holds it.
            var kept = message.DeepClone().AsObject();
            if (kept["params"]?["_meta"]?["api-key"] is JsonValue given && given.TryGetValue<string>(out var key))
                kept["params"]!["_meta"]!["api-key"] = "sha256:" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(key)));
            Shared.Append(Path.Combine(home, "requests.jsonl"), kept.ToJsonString() + "\n");
            try
            {
                if (Replayed(method, p) is { } replayed)
                {
                    // What a real adapter was recorded to answer: a result (a new conversation's id is kept), or an error, sent as it was.
                    if (id is null) continue;
                    if (replayed["error"] is JsonNode error) throw new Refusal(error["code"]!.GetValue<int>(), error["message"]!.GetValue<string>());
                    if (replayed["exit"] is JsonValue exit) { Console.Error.Write(replayed["stderr"]?.GetValue<string>() ?? ""); return exit.GetValue<int>(); }   // dies there, saying why on its error stream
                    if (method == "session/new")
                    {
                        conversation = replayed["result"]?["sessionId"]?.GetValue<string>() ?? conversation;
                        CountTurns(conversation, 0);
                    }
                    // Test-only: a recorded turn's `updates` (usage, tool calls, a rate limit's meta) are sent in their order before its answer; one recorded as
                    // `{ask}` is the permission request the adapter sent there, answered before the next goes.
                    foreach (var update in replayed["updates"] as JsonArray ?? [])
                        if (update?["ask"] is JsonObject ask) Permission(ask.DeepClone().AsObject());
                        else Send(new JsonObject { ["method"] = "session/update", ["params"] = new JsonObject { ["sessionId"] = conversation, ["update"] = update!.DeepClone() } });
                    Send(new JsonObject { ["id"] = id.DeepClone(), ["result"] = replayed["result"]?.DeepClone() ?? new JsonObject() });
                    continue;
                }
                var result = Handle(method, p);
                if (id is not null && result is not null) Send(new JsonObject { ["id"] = id.DeepClone(), ["result"] = result });
                if (gone) return 0;   // between turns: its answer was sent first
            }
            catch (Refusal r)
            {
                if (id is not null) Send(new JsonObject { ["id"] = id.DeepClone(), ["error"] = new JsonObject { ["code"] = r.Code, ["message"] = r.Message } });
            }
            catch (Exit e) { return e.Code; }
        }
        return 0;
    }

    // `replay.json` maps a method (a config option's as `session/set_config_option:<id>`) to `{"result": ...}` (with the `updates` sent before it), `{"error": {code, message}}` or
    // `{"stderr": words, "exit": code}`, or `{"sequence": [...]}` of those, one for each ask in turn.
    static JsonObject? Replayed(string method, JsonObject p)
    {
        var file = Path.Combine(home, "replay.json");
        if (!File.Exists(file) || JsonNode.Parse(Shared.Read(file)) is not JsonObject replay) return null;
        var key = method == "session/set_config_option" ? method + ":" + p["configId"]?.GetValue<string>() : method;
        if (replay[key] is not JsonObject answer) return null;
        // {"sequence": [answer, ...]} answers successive asks of the method in turn, the last again and again.
        if (answer["sequence"] is not JsonArray sequence) return answer;
        var asked = Asked[key] = Asked.GetValueOrDefault(key) + 1;
        return sequence[Math.Min(asked, sequence.Count) - 1] as JsonObject;
    }

    static readonly Dictionary<string, int> Asked = [];

    static JsonArray ConfigOptions() => new(
        Option("model", "model", model, Models),
        Option("effort", "thought_level", "default", ["default", "low", "medium", "high"]));

    static JsonObject Modes() => new() { ["currentModeId"] = accessMode ?? "auto" };

    static JsonObject Option(string id, string category, string current, string[] values) => new()
    {
        ["id"] = id, ["category"] = category, ["type"] = "select", ["currentValue"] = current,
        ["options"] = new JsonArray(values.Select(v => (JsonNode)new JsonObject { ["value"] = v, ["name"] = v }).ToArray()),
    };

    static JsonNode? Handle(string method, JsonObject p)
    {
        switch (method)
        {
            case "initialize":
                Shared.Write(Path.Combine(home, "initialize.json"), p.ToJsonString());
                var resume = !File.Exists(Path.Combine(home, "load-only"));
                return new JsonObject
                {
                    ["protocolVersion"] = 1,
                    ["authMethods"] = new JsonArray(new JsonObject { ["id"] = "stub-login", ["name"] = "Stub login" }),
                    ["agentCapabilities"] = new JsonObject
                    {
                        ["loadSession"] = true,
                        ["sessionCapabilities"] = resume ? new JsonObject { ["resume"] = new JsonObject() } : new JsonObject(),
                    },
                };
            case "authenticate":
                // Test-only: the owner's browser, which a capture holds open to show the sign-in's phases. It lets go after a minute whatever the file says, so no stub outlives its run.
                if (File.Exists(Path.Combine(home, "login-die"))) throw new Exit(3);   // the agent ends mid sign-in
                for (var held = System.Diagnostics.Stopwatch.StartNew(); File.Exists(Path.Combine(home, "login-hold")) && held.Elapsed < TimeSpan.FromMinutes(1);) Thread.Sleep(20);
                if (File.Exists(Path.Combine(home, "login-refused"))) throw new Refusal(-32000, "login not completed");
                if (File.Exists(Path.Combine(home, "login-crashed"))) throw new Refusal(-32603, "browser flow cancelled");
                Shared.Write(Path.Combine(home, "authenticated"), p["methodId"]!.GetValue<string>());
                File.Delete(Path.Combine(home, "signed-out"));
                return new JsonObject();
            case "session/new":
                if (File.Exists(Path.Combine(home, "signed-out"))) throw new Refusal(-32000, "Authentication required");
                Shared.Write(Path.Combine(home, "mcp-servers"), p["mcpServers"]?.ToJsonString() ?? "null");   // what the client handed the agent to call
                conversation = "stub-" + Guid.NewGuid().ToString("N")[..8];
                CountTurns(conversation, 0);
                toolServer = (p["mcpServers"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(s => s["type"]?.GetValue<string>() == "acp")?["serverId"]?.GetValue<string>();
                return new JsonObject { ["sessionId"] = conversation, ["configOptions"] = ConfigOptions(), ["modes"] = Modes() };
            case "session/resume":
            case "session/load":
                conversation = p["sessionId"]!.GetValue<string>();
                if (!File.Exists(Turns(conversation))) throw new Refusal(-32002, "unknown conversation " + conversation);
                toolServer = (p["mcpServers"] as JsonArray)?.OfType<JsonObject>().FirstOrDefault(s => s["type"]?.GetValue<string>() == "acp")?["serverId"]?.GetValue<string>();   // a resumed session is served too
                if (method == "session/load") Update("agent_message_chunk", "replayed from before");
                return new JsonObject { ["configOptions"] = ConfigOptions(), ["modes"] = Modes() };
            case "session/set_mode":
                Shared.Write(Path.Combine(home, "mode"), accessMode = p["modeId"]!.GetValue<string>());
                Send(new JsonObject { ["method"] = "session/update", ["params"] = new JsonObject   // the mode it runs in now, as the protocol says it
                    { ["sessionId"] = conversation, ["update"] = new JsonObject { ["sessionUpdate"] = "current_mode_update", ["currentModeId"] = accessMode } } });
                return new JsonObject();
            case "session/set_config_option":
                var value = p["value"]!.GetValue<string>();
                if (p["configId"]!.GetValue<string>() == "model")
                {
                    if (!Models.Contains(value) || File.Exists(Path.Combine(home, "reject-model"))) throw new Refusal(-32602, "model not offered: " + value);
                    model = value;
                }
                return new JsonObject { ["configOptions"] = new JsonArray(new JsonObject { ["id"] = p["configId"]!.DeepClone(), ["currentValue"] = value }) };
            case "session/prompt":
                return Prompt(p["prompt"]![0]!["text"]!.GetValue<string>());
            default:
                return null;
        }
    }

    static JsonNode Prompt(string text)
    {
        if (Environment.GetEnvironmentVariable("STUB_RECORD") is { Length: > 0 } record) Shared.Append(Path.Combine(record, $"prompts-{Environment.ProcessId}.txt"), text + "\n");
        var turns = int.Parse(Shared.Read(Turns(conversation))) + 1;
        CountTurns(conversation, turns);
        if (text.Contains("stub:mode ")) Send(new JsonObject { ["method"] = "session/update", ["params"] = new JsonObject { ["sessionId"] = conversation, ["update"] = new JsonObject
            { ["sessionUpdate"] = "current_mode_update", ["currentModeId"] = text[(text.IndexOf("stub:mode ", StringComparison.Ordinal) + "stub:mode ".Length)..].Split('\n')[0].TrimEnd('\r') } } });
        if (text.Contains("stub:deaf"))   // asks a thousand times and reads none of the answers, as an agent that stopped reading leaves them
            for (var asked = 0; asked < 1000; asked++)
                Send(new JsonObject { ["id"] = 10_000 + asked, ["method"] = "session/request_permission", ["params"] = new JsonObject
                {
                    ["sessionId"] = conversation, ["options"] = new JsonArray(new JsonObject { ["optionId"] = "no", ["name"] = "Reject", ["kind"] = "reject_once" }),
                    ["toolCall"] = new JsonObject { ["title"] = "Edit a.txt", ["kind"] = "edit", ["_meta"] = new JsonObject { ["claudeCode"] = new JsonObject { ["toolName"] = "Write" } } },
                } });
        if (text.Contains("stub:hold")) while (!File.Exists(Path.Combine(home, "release"))) Thread.Sleep(10);
        if (text.Contains("stub:crash")) { Console.Error.WriteLine("stub crashed"); throw new Exit(3); }
        if (text.Contains("stub:internal")) throw new Refusal(-32000, "internal error");
        if (text.Contains("stub:leak")) { Console.Error.WriteLine($"at https://user:hunter2@host.example/v1"); throw new Exit(3); }
        // Test only (this program is referenced by test projects alone and never ships): the words a provider's overload error carries,
        // so a test can see a part end as transient and be retried.
        // While a file named `provider-down` is in the account home, every prompt meets it, so a retry (which carries no cue) meets it too.
        if (text.Contains("stub:overloaded") || File.Exists(Path.Combine(home, "provider-down"))) throw new Refusal(-32000, "API Error: 529 overloaded_error");
        if (text.Contains("stub:signout")) throw new Refusal(-32000, "authentication required");
        if (text.Contains("stub:refuse")) return Stop("refusal");
        if (text.Contains("stub:quiet")) return Stop("end_turn");   // a turn that says nothing
        if (text.Contains("stub:gone")) { gone = true; return Stop("end_turn"); }
        if (text.Contains("stub:limit")) { Update("agent_message_chunk", "You've hit your session limit · resets 7am (UTC)"); return Stop("end_turn"); }
        if (text.Contains("stub:allowkeys"))
        {
            // The same name under another title, then the same title under another kind and name.
            var answers = new[] { Ask("Edit a.txt", "edit", "Write", ""), Ask("Edit b.txt", "edit", "Write", ""), Ask("Edit b.txt", "execute", "Bash", "") };
            Update("agent_message_chunk", "answers: " + string.Join(" ", answers));
            return Stop("end_turn");
        }
        if (text.Contains("stub:helper "))
        {
            // `stub:helper <words>|<more>`: a helper the session started, as Claude's adapter reports one in the session: a Task call, the helper's words and call stamped with its id, the session's own words
            // around the helper's call, and the helper speaking again after them (a background helper does).
            var both = text[(text.IndexOf("stub:helper ", StringComparison.Ordinal) + "stub:helper ".Length)..].Split('\n')[0].TrimEnd('\r').Split('|', 2);
            Call("task1", "in_progress", null, "Task");
            Update("agent_message_chunk", "helper before", "task1");
            Update("agent_message_chunk", both[0]);
            Call("h1", "in_progress", "task1", "Read");
            Call("h1", "completed", "task1", "Read");
            Update("agent_message_chunk", both[^1]);
            Update("agent_message_chunk", "helper after", "task1");
            return Stop("end_turn");
        }
        if (text.Contains("stub:ask ") || text.Contains("stub:helperask "))
        {
            // `stub:ask <tool> <raw input>` on each line it stands on: one permission ask for each, in order, with that tool and raw input; it says what each came to. `stub:helperask` asks the same
            // from a helper (after a Task call, its id on the ask as Claude's adapter stamps it).
            var answers = text.Split('\n').Select(l => (Line: l, Helper: l.Contains("stub:helperask "))).Where(l => l.Helper || l.Line.Contains("stub:ask "))
                .Select(l => (Cue: l.Line[(l.Line.IndexOf(l.Helper ? "stub:helperask " : "stub:ask ", StringComparison.Ordinal) + (l.Helper ? 15 : 9))..].TrimEnd('\r'), l.Helper))
                .Select(l => { if (l.Helper) Call("task1", "in_progress", null, "Task"); return Ask(l.Cue, "execute", l.Cue[..Math.Max(0, l.Cue.IndexOf(' '))], Raw(l.Cue[(l.Cue.IndexOf(' ') + 1)..]), parent: l.Helper ? "task1" : null); }).ToList();
            Update("agent_message_chunk", "asked: " + string.Join(" ", answers));
            return Stop("end_turn");
        }
        if (text.Contains("stub:twice "))
        {
            // Two messages with a finished call between them: the words after the cue, split at the first `|`.
            var both = text[(text.IndexOf("stub:twice ", StringComparison.Ordinal) + "stub:twice ".Length)..].Split('|', 2);
            Update("agent_message_chunk", both[0]);
            Send(new JsonObject { ["method"] = "session/update", ["params"] = new JsonObject
                { ["sessionId"] = conversation, ["update"] = new JsonObject { ["sessionUpdate"] = "tool_call", ["toolCallId"] = "t1", ["status"] = "completed" } } });
            Update("agent_message_chunk", both[^1]);
            return Stop("end_turn");
        }
        if (text.Contains("stub:build "))
        {
            // `stub:build <file> <text>` on a line of its own: writes the file in the working directory and commits it on the current branch.
            var cue = text[(text.IndexOf("stub:build ", StringComparison.Ordinal) + "stub:build ".Length)..].Split('\n')[0].TrimEnd('\r');
            var cut = cue.IndexOf(' ');
            var name = cut < 0 ? cue : cue[..cut];
            Shared.Write(Path.GetFullPath(name), cut < 0 ? "" : cue[(cut + 1)..]);
            Git("add", "-A");
            Git("-c", "user.name=stub", "-c", "user.email=stub@example.invalid", "-c", "commit.gpgsign=false", "commit", "-q", "-m", "stub builds " + name);
            Update("agent_message_chunk", "built ");   // one message in two chunks, as an agent streams it
            Update("agent_message_chunk", name);
            return Stop("end_turn");
        }
        if (text.Contains("stub:tool "))
        {
            // `stub:tool <name> <json arguments>` on a line, one call a line in order: the way a real adapter serves its model an `acp` server's tool (recorded in 11-actors.md):
            // `server/discover`, `tools/list`, then `tools/call`, each an `mcp/message` request to the client. It says what each call came to.
            var said = new List<string>();
            foreach (var line in text.Split((char)10).Where(l => l.Contains("stub:tool ")))
            {
                var cue = line[(line.IndexOf("stub:tool ", StringComparison.Ordinal) + "stub:tool ".Length)..].TrimEnd((char)13);
                var cut = cue.IndexOf(' ');
                if (accessMode is "default" && Ask("", "other", "mcp__daoris__" + cue[..cut], JsonNode.Parse(cue[(cut + 1)..]), served: true) == "no")   // Claude's ask mode asks about a served tool as about any
                {
                    Update("agent_message_chunk", "the call was refused");
                    return Stop("end_turn");
                }
                var called = Mcp("server/discover", null);
                var listed = Mcp("tools/list", null);
                var back = Mcp("tools/call", new JsonObject { ["name"] = cue[..cut], ["arguments"] = JsonNode.Parse(cue[(cut + 1)..]) });
                var tools = string.Join(",", (listed?["result"]?["tools"] as JsonArray ?? []).Select(t => t!["name"]!.GetValue<string>()));
                var answer = back?["error"] is JsonObject e ? "error " + e["message"]
                    : (back?["result"]?["isError"]?.GetValue<bool>() == true ? "failed " : "") + back?["result"]?["content"]?[0]?["text"]?.GetValue<string>();
                said.Add($"tools [{tools}] discover {(called?["result"]?["supportedVersions"] is null ? "bad" : "ok")}: {answer}");
            }
            Update("agent_message_chunk", string.Join(" | ", said));
            return Stop("end_turn");
        }
        if (text.Contains("stub:echo"))   // says the whole prompt it was given
        {
            Update("agent_message_chunk", text);
            return Stop("end_turn");
        }
        if (text.Contains("stub:say "))
        {
            Update("agent_message_chunk", text[(text.IndexOf("stub:say ", StringComparison.Ordinal) + "stub:say ".Length)..].Split('\n')[0].TrimEnd('\r'));
            return Stop("end_turn");
        }
        if (text.Contains("stub:calling"))
        {
            // A call stays open until `release` exists; the turn is silent meanwhile and after.
            Send(new JsonObject { ["method"] = "session/update", ["params"] = new JsonObject
                { ["sessionId"] = conversation, ["update"] = new JsonObject { ["sessionUpdate"] = "tool_call", ["toolCallId"] = "c1", ["status"] = "in_progress" } } });
            Update("agent_message_chunk", "calling");
            while (!File.Exists(Path.Combine(home, "release"))) Thread.Sleep(10);
            Send(new JsonObject { ["method"] = "session/update", ["params"] = new JsonObject
                { ["sessionId"] = conversation, ["update"] = new JsonObject { ["sessionUpdate"] = "tool_call_update", ["toolCallId"] = "c1", ["status"] = "completed" } } });
            Update("agent_message_chunk", "call done");
            return WaitForCancel();
        }
        if (text.Contains("stub:spawn"))
        {
            var held = Path.Combine(home, "child-lock");
            using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["idle", held]) { UseShellExecute = false, CreateNoWindow = true })!;
            while (!File.Exists(held)) Thread.Sleep(10);
            Update("agent_message_chunk", "child holds " + held);
            return WaitForCancel();
        }
        if (text.Contains("stub:wait"))
        {
            Update("agent_message_chunk", "waiting");
            return WaitForCancel();
        }
        Update("agent_message_chunk", $"answer {turns}: {text}");
        return Stop("end_turn");
    }

    static void Git(params string[] arguments)
    {
        var info = new ProcessStartInfo("git") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(30_000)) { process.Kill(true); throw new Refusal(-32000, "git timed out"); }
        if (process.ExitCode != 0) throw new Refusal(-32000, $"git {arguments[^1]} failed: {error.Result}");
    }

    static JsonNode WaitForCancel()
    {
        while (Console.In.ReadLine() is { } line)
            if (JsonNode.Parse(line)?["method"]?.GetValue<string>() == "session/cancel") return Stop("cancelled");
        throw new Exit(0);
    }

    // One MCP request to the client over the agent's connection; the inner outcome (`{ result }` or `{ error }`) comes back in the ACP response.
    static JsonNode? Mcp(string method, JsonObject? parameters)
    {
        var id = 9100 + ++toolCalls;
        Send(new JsonObject
        {
            ["id"] = id, ["method"] = "mcp/message",
            ["params"] = new JsonObject { ["serverId"] = toolServer, ["requestId"] = "stub-" + id, ["method"] = method, ["params"] = parameters ?? new JsonObject() },
        });
        while (Console.In.ReadLine() is { } line)
            if (JsonNode.Parse(line) is JsonObject m && m["id"]?.GetValue<int>() == id) return m["result"];
        throw new Exit(0);
    }

    // The raw input of a `stub:ask` cue: JSON as written, else the words themselves as a string (`stub:ask Bash ls`), where a parse error once ended the part as fatal.
    static JsonNode? Raw(string text) { try { return JsonNode.Parse(text); } catch (System.Text.Json.JsonException) { return JsonValue.Create(text); } }

    static string Ask(string title, string kind, string name, JsonNode? detail, bool served = false, string? parent = null)
    {
        if (accessMode is "bypassPermissions") return "auto";   // the harness's no-ask mode: no ask arises, everything is pre-approved
        return Permission(new JsonObject
        {
            ["toolCall"] = new JsonObject
            {
                ["title"] = title, ["kind"] = kind, ["rawInput"] = detail,
                ["_meta"] = new JsonObject { ["claudeCode"] = new JsonObject { ["toolName"] = name, ["mcpServer"] = served ? new JsonObject { ["name"] = "daoris", ["source"] = "dynamic" } : null, ["parentToolUseId"] = parent } },
            },
            ["options"] = new JsonArray(
                File.Exists(Path.Combine(home, "always-only"))   // an agent that offers no once option to allow
                    ? new JsonObject { ["optionId"] = "always", ["name"] = "Always allow", ["kind"] = "allow_always" }
                    : new JsonObject { ["optionId"] = "yes", ["name"] = "Allow", ["kind"] = "allow_once" },
                new JsonObject { ["optionId"] = "no", ["name"] = "Reject", ["kind"] = "reject_once" }),
        });
    }

    // One permission request to the client; the option it chose, or "cancelled".
    static string Permission(JsonObject ask)
    {
        ask["sessionId"] = conversation;
        Send(new JsonObject { ["id"] = 9000, ["method"] = "session/request_permission", ["params"] = ask });
        while (Console.In.ReadLine() is { } line)
            if (JsonNode.Parse(line) is JsonObject m && m["id"]?.GetValue<int>() == 9000)
            {
                var chosen = m["result"]?["outcome"]?["optionId"]?.GetValue<string>() ?? "cancelled";
                Shared.Append(Path.Combine(home, "answers"), chosen + "\n");   // what each ask came to, in order
                return chosen;
            }
        throw new Exit(0);
    }

    // The model that ran is named where the real adapters name it: `_meta.quota.model_usage[]`; while `no-usage` exists the turn names none.
    static JsonNode Stop(string reason) => new JsonObject
    {
        ["stopReason"] = reason,
        ["_meta"] = File.Exists(Path.Combine(home, "no-usage")) ? null : new JsonObject { ["quota"] = new JsonObject { ["model_usage"] = new JsonArray(
            new JsonObject { ["model"] = model, ["token_count"] = new JsonObject { ["totalTokens"] = 10 } }) } },
    };

    // A helper's update carries the call that started it where Claude's adapter stamps it: `_meta.claudeCode.parentToolUseId`.
    static void Update(string kind, string text, string? parent = null) => Send(new JsonObject
    {
        ["method"] = "session/update",
        ["params"] = new JsonObject
        {
            ["sessionId"] = conversation,
            ["update"] = Stamped(new JsonObject { ["sessionUpdate"] = kind, ["content"] = new JsonObject { ["type"] = "text", ["text"] = text } }, parent),
        },
    });

    static void Call(string id, string status, string? parent, string name) => Send(new JsonObject
    {
        ["method"] = "session/update",
        ["params"] = new JsonObject
        {
            ["sessionId"] = conversation,
            ["update"] = Stamped(new JsonObject { ["sessionUpdate"] = status == "in_progress" ? "tool_call" : "tool_call_update", ["toolCallId"] = id, ["status"] = status, ["title"] = name }, parent),
        },
    });

    static JsonObject Stamped(JsonObject update, string? parent)
    {
        if (parent is not null) update["_meta"] = new JsonObject { ["claudeCode"] = new JsonObject { ["parentToolUseId"] = parent } };
        return update;
    }

    static void Send(JsonObject message)
    {
        message["jsonrpc"] = "2.0";
        Console.WriteLine(message.ToJsonString());
    }

    static string Turns(string id) => Path.Combine(home, "conversations", id);

    // Replaced whole, so a test reading the count while a turn starts sees the old or the new, never a file open for writing.
    static void CountTurns(string id, int turns)
    {
        var temp = Path.Combine(home, "conversations", id + ".tmp");
        Shared.Write(temp, turns.ToString());
        Shared.Move(temp, Turns(id));
    }

    sealed class Refusal(int code, string message) : Exception(message) { public int Code { get; } = code; }
    sealed class Exit(int code) : Exception { public int Code { get; } = code; }

    static bool gone;
}
