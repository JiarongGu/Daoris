using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

namespace Daoris.Testing;

// A stand-in agent for tests: one logic, which this project's executable runs as a process of its own (the real side) and an in-memory process runs in
// the test's own (MemoryProcesses). `acp` (the default, as an account of Claude launched in its place has no argument) speaks the agent side of the Agent Client Protocol; `usage` answers the way an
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
public static partial class StubAgent
{
    /// <summary>The stub's executable, this project's, beside the test assembly that references it.</summary>
    public static string Executable { get; } = Path.Combine(AppContext.BaseDirectory, "Daoris.Testing" + (OperatingSystem.IsWindows() ? ".exe" : ""));

    /// <summary>A process host that runs the stub in memory wherever a spec names its executable, and refuses every other program.</summary>
    public static MemoryProcesses InMemory() => new(spec => string.Equals(Path.GetFullPath(spec.Program), Executable, StringComparison.OrdinalIgnoreCase) ? Run : null);

    public static int Run(ProgramIo io)
    {
        try { return Act(io); }
        catch (Exception e) when (e is not OperationCanceledException && !io.Ended.IsCancellationRequested)
        {
            io.Error.WriteLine($"stub crashed: {e.Message} ({e.GetType().Name})");
            return 70;
        }
    }

    static int Act(ProgramIo io)
    {
        var args = io.Arguments.ToArray();
        var home = io.Variable("DAORIS_STUB_HOME") ?? io.Variable("CLAUDE_CONFIG_DIR") ?? io.Variable("CODEX_HOME") ?? io.Variable("GEMINI_CLI_HOME") ?? io.Folder;
        Directory.CreateDirectory(Path.Combine(home, "conversations"));
        // The `-c key=value` settings before the command, as Codex's own CLI takes them; the transport's app-server keeps them, one per line, in `app-server-settings`.
        var settings = new List<string>();
        for (; args.Length >= 2 && args[0] == "-c"; args = args[2..]) settings.Add(args[1]);

        if (args.FirstOrDefault() is null or "acp" or "usage") Credentials.Refresh(home);
        switch (args.FirstOrDefault() ?? "acp")
        {
            case "acp": return new Acp(io, home).Run();
            case "--acp": return new Acp(io, home).Run(args);   // started as Gemini CLI is: its answers are the `replay.json` a test writes in the home, shaped as Gemini CLI 0.72.1 answers
            case "usage":
                Shared.Append(Path.Combine(home, "usage-reads"), "read\n");
                while (File.Exists(Path.Combine(home, "usage-hold"))) io.Pause(20);
                if (File.Exists(Path.Combine(home, "usage-empties"))) Credentials.Write(home, "", "", 0);
                if (File.Exists(Path.Combine(home, "usage-fails")))   // dies with its reason on the error stream, a machine path in it
                {
                    io.Error.WriteLine("boom sk-ant-api03-ABCDEFGHIJKLMNOPQRSTUV0123456789 https://user:pw@example.invalid/x cannot open " + Path.Combine(home, "secret place", "x.json"));
                    return 3;
                }
                var file = Path.Combine(home, "usage.json");
                io.Out.WriteLine(File.Exists(file) ? Shared.Read(file).ReplaceLineEndings("") : "{\"windows\":[{\"lengthMinutes\":300,\"used\":0.25,\"resetsAt\":null}]}");
                return 0;
            case "app-server":
                if ((io.Variable("CODEX_HOME") ?? io.Variable("DAORIS_STUB_HOME")) is null) { io.Error.WriteLine("no CODEX_HOME"); return 2; }   // never its working folder: a test sees which home it was given
                var first = io.In.ReadLine();   // the transport declares experimentalApi, the usage read does not: only the transport takes the script
                if (first?.Contains("experimentalApi") == true) Shared.Write(Path.Combine(home, "app-server-settings"), string.Join('\n', settings));
                if (first?.Contains("experimentalApi") == true && Script.Claim(home) is { } script) return new Script(io).Play(home, script, first);
                var login = new Login(io);
                string? late = null;   // an account read held back until the rate-limit read is answered, while `account-read-late` exists
                for (var line = first; line is not null; line = io.In.ReadLine())
                    if (JsonNode.Parse(line) is JsonObject { } call && call["id"] is { } id && call["method"]?.GetValue<string>() is { } method)
                    {
                        var said = Path.Combine(home, "account-read.json");
                        var body = method switch
                        {
                            "account/read" when File.Exists(Path.Combine(home, "account-read-fails")) => Login.Refused("account read failed"),
                            "account/read" when File.Exists(Path.Combine(home, "signed-out")) => new JsonObject { ["result"] = new JsonObject { ["account"] = null, ["requiresOpenaiAuth"] = true } },
                            "account/login/start" => login.Start(home, call["params"]),
                            "account/login/cancel" => login.Cancel(home, call["params"]),
                            "account/read" => File.Exists(said) ? JsonNode.Parse(Shared.Read(said))!.AsObject() : new JsonObject { ["result"] = new JsonObject { ["account"] = new JsonObject { ["type"] = "chatgpt", ["email"] = "someone@example.invalid", ["planType"] = "plus" }, ["requiresOpenaiAuth"] = false } },
                            "account/rateLimits/read" when File.Exists(Path.Combine(home, "rate-limits-fails")) => new JsonObject { ["error"] = new JsonObject { ["code"] = -32603, ["message"] = "rate limits failed" } },
                            "account/rateLimits/read" => new JsonObject { ["result"] = new JsonObject { ["rateLimits"] = new JsonObject { ["planType"] = "plus", ["primary"] = new JsonObject { ["usedPercent"] = 20, ["windowDurationMins"] = 300, ["resetsAt"] = 1796130000 } } } },
                            _ => new JsonObject { ["result"] = new JsonObject() },
                        };
                        body["id"] = id.DeepClone();
                        if (method == "account/read" && File.Exists(Path.Combine(home, "account-read-late"))) { late = body.ToJsonString(); continue; }
                        io.Out.WriteLine(body.ToJsonString());
                        if (late is not null && method == "account/rateLimits/read") { io.Out.WriteLine(late); late = null; }
                        if (method == "account/login/start" && body["result"]?["loginId"] is { } started) login.Run(home, started.GetValue<string>());
                    }
                return 0;
            case "login":
                // Test-only: the program an adapter's `terminal-auth` method names (Claude's `--cli auth login`): it says where to sign in as Claude's does (a hyperlink escape round the address),
                // records its arguments, waits while `login-hold` exists (the owner at the browser; a minute at most), and ends signed in.
                Shared.Write(Path.Combine(home, "login-args"), string.Join(' ', args.Skip(1)));
                io.Out.WriteLine("Opening browser to sign in...");
                io.Out.WriteLine("If the browser didn't open, visit:\n\u001b]8;;https://login.test/authorize?abc\u0007https://login.test/authorize?abc\u001b]8;;\u0007");
                io.Out.Write("Paste code here if prompted > ");
                for (var held = Stopwatch.StartNew(); File.Exists(Path.Combine(home, "login-hold")) && held.Elapsed < TimeSpan.FromMinutes(1);) io.Pause(20);
                if (!File.Exists(Path.Combine(home, "login-refused"))) File.Delete(Path.Combine(home, "signed-out"));
                return 0;
            case "idle":
                using (new FileStream(args[1], FileMode.Create, FileAccess.ReadWrite, FileShare.None)) io.Pause(Timeout.Infinite);
                return 0;
            case "--system-prompt-snapshot":
                // Test-only: Claude's usage read (`-p --input-format stream-json`, the stub named as Claude's program), answered with `claude-usage.json` as one line where it exists.
                var answer = Path.Combine(home, "claude-usage.json");
                if (!File.Exists(answer)) return 2;
                io.In.ReadLine();
                io.Out.WriteLine(Shared.Read(answer).ReplaceLineEndings(""));
                return 0;
            default:
                io.Error.WriteLine("usage: stub acp|usage|idle");
                return 2;
        }
    }

    // Test-only: the server's side of one `codex app-server` conversation, played from `app-server-script.jsonl` in the home (the shape of Recordings/codex-app-server-*.jsonl: a `{dir, msg}` per line).
    // The first app-server process to start takes the file (so the usage read that follows a turn answers as before); an `in` frame is sent as it is (a `stderr` one to the error stream, an `exit` one ends the process), and an `out` frame
    // waits for the client's next line, which is kept in `app-server-received.jsonl`. When the script ends the process keeps reading, and keeping, until its input does. An `in` frame marked `asked`
    // answers a thread's open as a server that honours what it was asked does: its result's sandbox, approvals and reviewer are those of the open the client last sent, in the reply's own shapes.
    sealed class Script(ProgramIo io)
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

        public int Play(string home, string[] frames, string? first)
        {
            var received = Path.Combine(home, "app-server-received.jsonl");
            string? last = null;
            foreach (var frame in frames.Select(f => JsonNode.Parse(f)!))
                if (frame["dir"]!.GetValue<string>() != "in")
                {
                    var line = first ?? io.In.ReadLine();
                    first = null;
                    if (line is null) return 0;
                    Shared.Append(received, line + "\n");
                    last = line;
                }
                else if (frame["msg"]!["stderr"] is { } words) io.Error.Write(words.GetValue<string>());
                else if (frame["msg"]!["exit"] is not null) return 0;   // the server ends here, its client having heard what came before
                else io.Out.WriteLine(Answered(frame, last).ToJsonString());
            for (string? rest; (rest = io.In.ReadLine()) is not null;) Shared.Append(received, rest + "\n");
            return 0;
        }
    }

    // Test-only: the app-server's own login (`account/login/start`), in the schema's shapes, for an account `signed-out` names (its `account/read` says none). `chatgpt` answers a browser
    // address (refused, as when its callback port is held, while `browser-refused` exists), `chatgptDeviceCode` an address and a one-time code (refused in the Codex binary's words where
    // its server has it off, while `device-off` exists); each start's type is kept in `login-started`, and the process's id in `login-pid`. The login then waits while `login-hold` exists (a
    // minute at most) or until `account/login/cancel` names it (kept in `login-cancelled`), ends the process while `login-die` exists, says another login's end first while `login-stray` does,
    // and says `account/login/completed`: refused while `login-refused` exists, else signed in. `account-read-fails` makes every `account/read` an error.
    sealed class Login(ProgramIo io)
    {
        readonly ManualResetEventSlim cancelled = new();

        public JsonObject Start(string home, JsonNode? p)
        {
            var type = p?["type"]?.GetValue<string>() ?? "";
            Shared.Append(Path.Combine(home, "login-started"), type + "\n");
            Shared.Write(Path.Combine(home, "login-pid"), io.Id.ToString());
            if (type == "chatgpt" && File.Exists(Path.Combine(home, "browser-refused"))) return Refused("failed to start login server: Port 127.0.0.1:1455 is already in use");
            if (type == "chatgptDeviceCode" && File.Exists(Path.Combine(home, "device-off"))) return Refused("failed to request device code: device code login is not enabled for this Codex server. Use the browser login or verify the server URL.");
            return new JsonObject
            {
                ["result"] = type == "chatgpt" ? new JsonObject { ["type"] = type, ["loginId"] = "login-browser", ["authUrl"] = "https://auth.test/oauth/authorize?state=s" }
                    : new JsonObject { ["type"] = type, ["loginId"] = "login-device", ["verificationUrl"] = "https://auth.test/codex/device", ["userCode"] = "WXYZ-9876" },
            };
        }

        // On a thread of its own, as the server's login runs beside its reads; a crash there says what it was and ends the process as one on the main thread does.
        public void Run(string home, string login) => new Thread(() =>
        {
            try
            {
                for (var held = Stopwatch.StartNew(); File.Exists(Path.Combine(home, "login-hold")) && held.Elapsed < TimeSpan.FromMinutes(1) && !cancelled.Wait(20, io.Ended);) { }   // the cancel ends the wait at once
                if (File.Exists(Path.Combine(home, "login-die"))) io.Exit(3);
                var done = !cancelled.IsSet && !File.Exists(Path.Combine(home, "login-refused"));
                if (done) File.Delete(Path.Combine(home, "signed-out"));
                if (File.Exists(Path.Combine(home, "login-stray"))) Completed("another-login", false);
                Completed(login, done);
            }
            catch (Exception e) when (e is OperationCanceledException or IOException) { }   // the process ended under it
            catch (Exception e)
            {
                try { io.Error.WriteLine($"stub crashed: {e.Message} ({e.GetType().Name})"); io.Exit(70); }
                catch (Exception after) when (after is OperationCanceledException or IOException) { }
            }
        }) { IsBackground = true }.Start();

        void Completed(string login, bool done) =>
            io.Out.WriteLine(new JsonObject { ["method"] = "account/login/completed", ["params"] = new JsonObject { ["loginId"] = login, ["success"] = done, ["error"] = done ? null : "Login was not completed: access_denied" } }.ToJsonString());

        public JsonObject Cancel(string home, JsonNode? p)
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
}
