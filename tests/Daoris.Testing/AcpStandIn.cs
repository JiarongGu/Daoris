using System.Diagnostics;
using System.Text.Json;

namespace Daoris.Testing;

/// <summary>An ACP agent with no model behind it, as a real program: `acp`. It speaks in the shapes OpenCode documents for `opencode acp` (read at
/// opencode.ai/docs/acp on 2026-12-23, never recorded from a run). At any prompt it asks leave for one command, then hands back through the tools it was
/// given, saying what it was set to and what the answer to the command was. After `acp` may stand the variable without which it is not signed in.</summary>
static class AcpStandIn
{
    static readonly string[] Models = ["anthropic/claude-sonnet-5-6", "openai/gpt-6.3-astra"];

    public static async Task<int> RunAsync(string? signedInBy)
    {
        using var input = new StreamReader(Console.OpenStandardInput());
        await using var output = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
        const string session = "ses_1";
        string mode = "build", model = Models[0], effort = "default";
        Server? tools = null;
        var asked = 100;

        Task Send(object message) => output.WriteLineAsync(JsonSerializer.Serialize(message));
        Task Reply(JsonElement to, object result) => Send(new { jsonrpc = "2.0", id = to.GetProperty("id"), result });
        Task Update(object update) => Send(new { jsonrpc = "2.0", method = "session/update", @params = new { sessionId = session, update } });
        object Option(string id, string category, string current, params string[] values) => new
        {
            id, name = id, category, type = "select", currentValue = current, options = values.Select(value => new { value, name = value }),
        };
        object[] Options() => [Option("model", "model", model, Models), Option("effort", "thought_level", effort, model == Models[0] ? ["default", "high"] : ["default", "high", "xhigh"]),
            Option("mode", "mode", mode, "build", "careful", "reviewer")];

        // A request from this side: the client's own lines go on arriving until its answer.
        async Task<string> Leave(object toolCall)
        {
            var id = asked++;
            await Send(new
            {
                jsonrpc = "2.0", id, method = "session/request_permission", @params = new
                {
                    sessionId = session, toolCall, options = new[]
                    {
                        new { optionId = "once", kind = "allow_once", name = "Allow once" }, new { optionId = "always", kind = "allow_always", name = "Always allow" },
                        new { optionId = "reject", kind = "reject_once", name = "Reject" },
                    },
                },
            });
            while (await input.ReadLineAsync() is { } line)
                if (JsonElement.Parse(line) is var answer && answer.TryGetProperty("result", out var result) && answer.GetProperty("id").GetInt32() == id)
                    return result.GetProperty("outcome").TryGetProperty("optionId", out var chosen) ? chosen.GetString()! : "cancelled";
            throw new EndOfStreamException();
        }

        while (await input.ReadLineAsync() is { } line)
        {
            var request = JsonElement.Parse(line);
            var method = request.GetProperty("method").GetString();
            var given = request.TryGetProperty("params", out var p) ? p : default;
            switch (method)
            {
                case "initialize":
                    await Reply(request, new
                    {
                        protocolVersion = 1, authMethods = new[] { new { id = "opencode-login", name = "Login with opencode" } },
                        agentCapabilities = new { loadSession = true, promptCapabilities = new { image = true }, sessionCapabilities = new { close = new { }, delete = new { } } },
                    });
                    break;
                case "session/new" when signedInBy is not null && Environment.GetEnvironmentVariable(signedInBy) is null:
                    await Send(new { jsonrpc = "2.0", id = request.GetProperty("id"), error = new { code = -32000, message = "Authentication required" } });
                    break;
                case "session/new":
                    if (given.GetProperty("mcpServers").EnumerateArray().FirstOrDefault() is { ValueKind: JsonValueKind.Object } server) tools = await Server.OpenAsync(server);
                    await Reply(request, new { sessionId = session, configOptions = Options() });
                    break;
                case "session/set_config_option":
                    var value = given.GetProperty("value").GetString()!;
                    switch (given.GetProperty("configId").GetString())
                    {
                        case "mode": mode = value; break;
                        // A model starts at its own effort, whatever the one before had.
                        case "model": (model, effort) = (value, "default"); break;
                        default: effort = value; break;
                    }
                    await Reply(request, new { configOptions = Options() });
                    break;
                case "session/delete":
                    await Reply(request, new { });
                    break;
                case "session/prompt":
                    await Update(new { sessionUpdate = "agent_message_chunk", content = new { type = "text", text = "I will clear the old drafts first." } });
                    var shell = new { toolCallId = "call_1", title = "del drafts", kind = "execute", rawInput = new { command = "del drafts" } };
                    await Update(new { sessionUpdate = "tool_call", shell.toolCallId, shell.title, shell.kind, status = "pending", shell.rawInput });
                    var answer = await Leave(shell);
                    await Update(new { sessionUpdate = "tool_call_update", shell.toolCallId, status = answer == "once" ? "completed" : "failed" });
                    var door = new { toolCallId = "call_2", title = "daoris_hand_back", kind = "other" };
                    await Update(new { sessionUpdate = "tool_call", door.toolCallId, door.title, door.kind, status = "pending" });
                    if (await Leave(door) == "once")
                        await tools!.AskAsync("tools/call", new { name = "hand_back", arguments = new { result = $"{mode}, {model}, {effort}, command: {answer}" } });
                    await Update(new { sessionUpdate = "tool_call_update", door.toolCallId, status = "completed" });
                    await Update(new { sessionUpdate = "usage_update", used = 1540, size = 200000, cost = new { amount = 0.012, currency = "USD" } });
                    await Reply(request, new { stopReason = "end_turn", usage = new { inputTokens = 1200, outputTokens = 340, totalTokens = 1540 } });
                    break;
            }
        }
        tools?.Dispose();
        return 0;
    }

    /// <summary>A tool server started as the session names it, spoken to one request at a time.</summary>
    sealed class Server(Process process) : IDisposable
    {
        int last;

        public static async Task<Server> OpenAsync(JsonElement named)
        {
            var start = new ProcessStartInfo(named.GetProperty("command").GetString()!, named.GetProperty("args").EnumerateArray().Select(a => a.GetString()!))
                { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true };
            var server = new Server(Process.Start(start)!);
            await server.AskAsync("initialize", new { protocolVersion = "2025-11-25", capabilities = new { }, clientInfo = new { name = "stand-in", version = "1" } });
            await server.AskAsync("tools/list", new { });
            return server;
        }

        public async Task<JsonElement> AskAsync(string method, object parameters)
        {
            var id = ++last;
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params = parameters }));
            while (await process.StandardOutput.ReadLineAsync() is { } line)
                if (JsonElement.Parse(line) is var reply && reply.TryGetProperty("id", out var to) && to.GetInt32() == id) return reply;
            throw new EndOfStreamException();
        }

        public void Dispose()
        {
            process.StandardInput.Close();
            process.Dispose();
        }
    }
}
