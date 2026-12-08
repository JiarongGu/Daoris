using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;

namespace Daoris.Testing;

public static partial class StubAgent
{
    // The agent side of the Agent Client Protocol, one instance a process.
    sealed class Acp(ProgramIo io, string home)
    {
        static readonly string[] Models = ["stub-small", "stub-large"];
        string model = Models[0];
        string? accessMode;
        string conversation = "";
        string? toolServer;
        int toolCalls;

        public int Run(string[]? argv = null)
        {
            // Where a test names a folder in STUB_RECORD, each agent writes its environment there and appends every prompt it is given, so a test can look in both.
            if (io.Variable("STUB_RECORD") is { Length: > 0 } record)
            {
                File.WriteAllLines(Path.Combine(record, $"env-{io.Id}.txt"), io.Environment.Select(v => $"{v.Key}={v.Value}"));
                File.WriteAllLines(Path.Combine(record, $"args-{io.Id}.txt"), argv ?? []);   // the arguments it was started with, one a line
            }
            while (io.In.ReadLine() is { } line)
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
                        if (replayed["exit"] is JsonValue exit) { io.Error.Write(replayed["stderr"]?.GetValue<string>() ?? ""); return exit.GetValue<int>(); }   // dies there, saying why on its error stream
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
        JsonObject? Replayed(string method, JsonObject p)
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

        readonly Dictionary<string, int> Asked = [];

        JsonArray ConfigOptions() => new(
            Option("model", "model", model, Models),
            Option("effort", "thought_level", "default", ["default", "low", "medium", "high"]));

        JsonObject Modes() => new() { ["currentModeId"] = accessMode ?? "auto" };

        static JsonObject Option(string id, string category, string current, string[] values) => new()
        {
            ["id"] = id, ["category"] = category, ["type"] = "select", ["currentValue"] = current,
            ["options"] = new JsonArray(values.Select(v => (JsonNode)new JsonObject { ["value"] = v, ["name"] = v }).ToArray()),
        };

        JsonNode? Handle(string method, JsonObject p)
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
                    for (var held = System.Diagnostics.Stopwatch.StartNew(); File.Exists(Path.Combine(home, "login-hold")) && held.Elapsed < TimeSpan.FromMinutes(1);) io.Pause(20);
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

        JsonNode Prompt(string text)
        {
            if (io.Variable("STUB_RECORD") is { Length: > 0 } record) Shared.Append(Path.Combine(record, $"prompts-{io.Id}.txt"), text + "\n");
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
            if (text.Contains("stub:hold")) while (!File.Exists(Path.Combine(home, "release"))) io.Pause(10);
            if (text.Contains("stub:crash")) { io.Error.WriteLine("stub crashed"); throw new Exit(3); }
            if (text.Contains("stub:internal")) throw new Refusal(-32000, "internal error");
            if (text.Contains("stub:leak")) { io.Error.WriteLine($"at https://user:hunter2@host.example/v1"); throw new Exit(3); }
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
                Shared.Write(Path.GetFullPath(name, io.Folder), cut < 0 ? "" : cue[(cut + 1)..]);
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
                while (!File.Exists(Path.Combine(home, "release"))) io.Pause(10);
                Send(new JsonObject { ["method"] = "session/update", ["params"] = new JsonObject
                    { ["sessionId"] = conversation, ["update"] = new JsonObject { ["sessionUpdate"] = "tool_call_update", ["toolCallId"] = "c1", ["status"] = "completed" } } });
                Update("agent_message_chunk", "call done");
                return WaitForCancel();
            }
            if (text.Contains("stub:spawn"))
            {
                var held = Path.Combine(home, "child-lock");
                io.Again(["idle", held]);
                while (!File.Exists(held)) io.Pause(10);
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

        void Git(params string[] arguments)
        {
            var info = new ProcessStartInfo("git") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = io.Folder };
            info.Environment.Clear();   // the agent's own environment, the one it was started with
            foreach (var (name, value) in io.Environment) info.Environment[name] = value;
            foreach (var a in arguments) info.ArgumentList.Add(a);
            using var process = Process.Start(info)!;
            var error = process.StandardError.ReadToEndAsync();
            process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(30_000)) { process.Kill(true); throw new Refusal(-32000, "git timed out"); }
            if (process.ExitCode != 0) throw new Refusal(-32000, $"git {arguments[^1]} failed: {error.Result}");
        }

        JsonNode WaitForCancel()
        {
            while (io.In.ReadLine() is { } line)
                if (JsonNode.Parse(line)?["method"]?.GetValue<string>() == "session/cancel") return Stop("cancelled");
            throw new Exit(0);
        }

        // One MCP request to the client over the agent's connection; the inner outcome (`{ result }` or `{ error }`) comes back in the ACP response.
        JsonNode? Mcp(string method, JsonObject? parameters)
        {
            var id = 9100 + ++toolCalls;
            Send(new JsonObject
            {
                ["id"] = id, ["method"] = "mcp/message",
                ["params"] = new JsonObject { ["serverId"] = toolServer, ["requestId"] = "stub-" + id, ["method"] = method, ["params"] = parameters ?? new JsonObject() },
            });
            while (io.In.ReadLine() is { } line)
                if (JsonNode.Parse(line) is JsonObject m && m["id"]?.GetValue<int>() == id) return m["result"];
            throw new Exit(0);
        }

        // The raw input of a `stub:ask` cue: JSON as written, else the words themselves as a string (`stub:ask Bash ls`), where a parse error once ended the part as fatal.
        static JsonNode? Raw(string text) { try { return JsonNode.Parse(text); } catch (System.Text.Json.JsonException) { return JsonValue.Create(text); } }

        string Ask(string title, string kind, string name, JsonNode? detail, bool served = false, string? parent = null)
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
        string Permission(JsonObject ask)
        {
            ask["sessionId"] = conversation;
            Send(new JsonObject { ["id"] = 9000, ["method"] = "session/request_permission", ["params"] = ask });
            while (io.In.ReadLine() is { } line)
                if (JsonNode.Parse(line) is JsonObject m && m["id"]?.GetValue<int>() == 9000)
                {
                    var chosen = m["result"]?["outcome"]?["optionId"]?.GetValue<string>() ?? "cancelled";
                    Shared.Append(Path.Combine(home, "answers"), chosen + "\n");   // what each ask came to, in order
                    return chosen;
                }
            throw new Exit(0);
        }

        // The model that ran is named where the real adapters name it: `_meta.quota.model_usage[]`; while `no-usage` exists the turn names none.
        JsonNode Stop(string reason) => new JsonObject
        {
            ["stopReason"] = reason,
            ["_meta"] = File.Exists(Path.Combine(home, "no-usage")) ? null : new JsonObject { ["quota"] = new JsonObject { ["model_usage"] = new JsonArray(
                new JsonObject { ["model"] = model, ["token_count"] = new JsonObject { ["totalTokens"] = 10 } }) } },
        };

        // A helper's update carries the call that started it where Claude's adapter stamps it: `_meta.claudeCode.parentToolUseId`.
        void Update(string kind, string text, string? parent = null) => Send(new JsonObject
        {
            ["method"] = "session/update",
            ["params"] = new JsonObject
            {
                ["sessionId"] = conversation,
                ["update"] = Stamped(new JsonObject { ["sessionUpdate"] = kind, ["content"] = new JsonObject { ["type"] = "text", ["text"] = text } }, parent),
            },
        });

        void Call(string id, string status, string? parent, string name) => Send(new JsonObject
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

        void Send(JsonObject message)
        {
            message["jsonrpc"] = "2.0";
            io.Out.WriteLine(message.ToJsonString());
        }

        string Turns(string id) => Path.Combine(home, "conversations", id);

        // Replaced whole, so a test reading the count while a turn starts sees the old or the new, never a file open for writing.
        void CountTurns(string id, int turns)
        {
            var temp = Path.Combine(home, "conversations", id + ".tmp");
            Shared.Write(temp, turns.ToString());
            Shared.Move(temp, Turns(id));
        }

        sealed class Refusal(int code, string message) : Exception(message) { public int Code { get; } = code; }
        sealed class Exit(int code) : Exception { public int Code { get; } = code; }

        bool gone;
    }
}
