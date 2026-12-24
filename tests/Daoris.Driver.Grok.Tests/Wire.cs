using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Driver.Acp;
using Daoris.Runtime.Protocol;
using Daoris.Runtime;
using Xunit;

namespace Daoris.Driver.Grok.Tests;

/// <summary>Lines trimmed from Grok Build 1.0.112 ACP runs on this machine: the shapes and values are its, the session id and paths are not.</summary>
static class Wire
{
    public const string SessionId = "01a28af5-0000-7000-8000-000000000001";

    public static readonly RunStart Start = new("s", 3, new Cast("grok", "grok-4.7", "low"), OwnRules.Free,
        ImmutableSortedDictionary<string, RunDoor>.Empty, [], "seed", null, "/work",
        ImmutableSortedDictionary<string, string>.Empty.Add("PATH", "given"));

    public static string Options(string model = "grok-4.7", string effort = "high") => Fill("""
        [{"id":"model","name":"Model","category":"model","type":"select","currentValue":"@MODEL@","options":[{"value":"grok-4.7","name":"Grok 4.7"},{"value":"grok-4.7-build-fast","name":"Grok 4.7 Fast"},{"value":"grok-4.6","name":"Grok 4.6"},{"value":"grok-4.5","name":"Grok 4.5"}]},
         {"id":"reasoning_effort","name":"Reasoning Effort","category":"thought_level","type":"select","currentValue":"@EFFORT@","options":[{"value":"xhigh","name":"Extra High"},{"value":"high","name":"High"},{"value":"medium","name":"Medium"},{"value":"low","name":"Low"}]}]
        """, ("@MODEL@", model), ("@EFFORT@", effort));

    public const string Initialized = """
        {"jsonrpc":"2.0","id":1,"result":{"protocolVersion":1,"agentCapabilities":{"loadSession":true,"promptCapabilities":{"image":true,"audio":false,"embeddedContext":true},"mcpCapabilities":{"http":true,"sse":true},"sessionCapabilities":{"list":{},"resume":{},"close":{}}},"authMethods":[{"id":"cached_token","name":"cached_token"}],"_meta":{"agentVersion":"1.0.112"}}}
        """;

    public static string Created(string model = "grok-4.7", string effort = "high") => Fill("""
        {"jsonrpc":"2.0","id":2,"result":{"sessionId":"@SESSION@","models":{"currentModelId":"@MODEL@","availableModels":[{"modelId":"grok-4.7","name":"Grok 4.7","_meta":{"totalContextTokens":256000,"supportsReasoningEffort":true,"reasoningEffort":"high"}},{"modelId":"grok-4.6","name":"Grok 4.6","_meta":{"totalContextTokens":256000,"supportsReasoningEffort":true}}]},"configOptions":@OPTIONS@}}
        """, ("@SESSION@", SessionId), ("@MODEL@", model), ("@OPTIONS@", Options(model, effort)));

    public static string Configured(int id, string model = "grok-4.7", string effort = "low") =>
        Fill("""{"jsonrpc":"2.0","id":@ID@,"result":{"configOptions":@OPTIONS@}}""", ("@ID@", id.ToString()), ("@OPTIONS@", Options(model, effort)));

    /// <summary>What a session of any program answers with once an option was set.</summary>
    public static string Took(int id, string options) => Fill("""{"id":@ID@,"result":{"configOptions":@OPTIONS@}}""", ("@ID@", id.ToString()), ("@OPTIONS@", options));

    public const string Setup = """{"jsonrpc":"2.0","method":"_x.ai/session/setup","params":{"method":"session/new","phase":"auth","sessionId":null}}""";
    public static readonly string Commands = Fill("""{"jsonrpc":"2.0","method":"session/update","params":{"sessionId":"@SESSION@","update":{"sessionUpdate":"available_commands_update","availableCommands":[{"name":"compact","description":"Compress conversation history to save context window","input":null}]}}}""", ("@SESSION@", SessionId));

    public static string Update(object update, string session = SessionId) =>
        JsonSerializer.Serialize(new { jsonrpc = "2.0", method = "session/update", @params = new { sessionId = session, update } });

    public static string Said(string text) => Update(new { sessionUpdate = "agent_message_chunk", content = new { type = "text", text } });
    public static string Thought(string text) => Update(new { sessionUpdate = "agent_thought_chunk", content = new { type = "text", text } });

    public const string CallId = "call-3a63ef1a-1eaa-49ed-b127-c1c31fd2ef16-0";
    public static readonly string ToolCall = Fill("""{"jsonrpc":"2.0","method":"session/update","params":{"sessionId":"@SESSION@","update":{"sessionUpdate":"tool_call","toolCallId":"@CALL@","title":"run_terminal_command","rawInput":{"command":"echo ok > made.txt","description":"Write ok into made.txt"},"_meta":{"x.ai/tool":{"version":1,"name":"run_terminal_command","kind":"execute","namespace":"grok_build","label":"Run Command","read_only":false}}},"_meta":{"totalTokens":18807,"promptId":"9235c3dc"}}}""", ("@SESSION@", SessionId), ("@CALL@", CallId));
    public static readonly string Pending = Fill("""{"jsonrpc":"2.0","method":"_x.ai/session_notification","params":{"sessionId":"@SESSION@","update":{"sessionUpdate":"pending_interaction","tool_call_id":"@CALL@","kind":"permission"}}}""", ("@SESSION@", SessionId), ("@CALL@", CallId));
    public static readonly string Permission = Fill("""{"jsonrpc":"2.0","id":0,"method":"session/request_permission","params":{"sessionId":"@SESSION@","toolCall":{"toolCallId":"@CALL@","kind":"execute","title":"Execute `echo ok > made.txt`","rawInput":{"variant":"Bash","command":"echo ok > made.txt","description":"Write ok into made.txt","is_background":false},"_meta":{"x.ai/tool":{"version":1,"name":"run_terminal_command","kind":"execute","namespace":"grok_build","label":"Run Command","read_only":false}}},"options":[{"optionId":"always-allow","name":"Yes, and don't ask again for bash commands","kind":"allow_always"},{"optionId":"allow-once","name":"Yes, proceed","kind":"allow_once"},{"optionId":"reject-once","name":"No, and tell Grok what to do differently","kind":"reject_once"},{"optionId":"reject-always","name":"No, and don't ask again for this command","kind":"reject_always"}]}}""", ("@SESSION@", SessionId), ("@CALL@", CallId));
    public static readonly string Rejected = Fill("""{"jsonrpc":"2.0","method":"session/update","params":{"sessionId":"@SESSION@","update":{"sessionUpdate":"tool_call_update","toolCallId":"@CALL@","status":"failed","content":[{"type":"content","content":{"type":"text","text":"User rejected the execution for tool `run_terminal_command`"}}],"_meta":{"toolNotRun":"rejected"}}}}""", ("@SESSION@", SessionId), ("@CALL@", CallId));

    public static string Completed(string text) => Update(new
    {
        sessionUpdate = "tool_call_update", toolCallId = CallId, status = "completed",
        content = new[] { new { type = "content", content = new { type = "text", text } } }
    });

    // An MCP tool reaches Grok's model through its use_tool, naming the server's tool as <server>__<tool>.
    public const string Door = "call-door-0";
    const string UseDoor = """ "rawInput":{"tool_name":"daoris__hand_back","arguments":{"result":"done"}},"_meta":{"x.ai/tool":{"version":1,"name":"use_tool","kind":"other","namespace":"grok_build","read_only":false}}""";
    public static readonly string DoorCall = Fill("""{"jsonrpc":"2.0","method":"session/update","params":{"sessionId":"@SESSION@","update":{"sessionUpdate":"tool_call","toolCallId":"@DOOR@","title":"use_tool",@USEDOOR@}}}""", ("@SESSION@", SessionId), ("@DOOR@", Door), ("@USEDOOR@", UseDoor));
    public static readonly string DoorPermission = Fill("""{"jsonrpc":"2.0","id":5,"method":"session/request_permission","params":{"sessionId":"@SESSION@","toolCall":{"toolCallId":"@DOOR@","kind":"other","title":"use_tool",@USEDOOR@},"options":[{"optionId":"always-allow","name":"Yes, always","kind":"allow_always"},{"optionId":"allow-once","name":"Yes, proceed","kind":"allow_once"},{"optionId":"reject-once","name":"No","kind":"reject_once"}]}}""", ("@SESSION@", SessionId), ("@DOOR@", Door), ("@USEDOOR@", UseDoor));
    public static readonly string OtherServer = Fill("""{"jsonrpc":"2.0","method":"session/update","params":{"sessionId":"@SESSION@","update":{"sessionUpdate":"tool_call","toolCallId":"call-other-0","title":"use_tool","rawInput":{"tool_name":"notes__recall","arguments":{}},"_meta":{"x.ai/tool":{"version":1,"name":"use_tool","kind":"other","namespace":"grok_build","read_only":false}}}}}""", ("@SESSION@", SessionId));

    public static string Stopped(int id, string reason = "end_turn", string model = "grok-4.7") => Fill("""
        {"jsonrpc":"2.0","id":@ID@,"result":{"stopReason":"@REASON@","_meta":{"sessionId":"@SESSION@","promptId":"7b40d6a2","totalTokens":18389,"modelId":"@MODEL@","inputTokens":16658,"outputTokens":1724,"cachedReadTokens":1536,"reasoningTokens":1047,"usage":{"inputTokens":16658,"outputTokens":1724,"totalTokens":18382,"cachedReadTokens":1536,"cacheCreationTokens":0,"reasoningTokens":1047,"modelCalls":1,"apiDurationMs":15312,"costUsdTicks":413560000,"numTurns":1}}}}
        """, ("@ID@", id.ToString()), ("@REASON@", reason), ("@SESSION@", SessionId), ("@MODEL@", model));

    // The three below are from the same version with no sign-in, on a model of this computer (2026-12-23).
    public static string Cancelled(int id, long tokens) => Fill("""
        {"jsonrpc":"2.0","id":@ID@,"result":{"stopReason":"cancelled","_meta":{"sessionId":"@SESSION@","promptId":"b8b75abe","totalTokens":@TOKENS@,"modelId":"grok-4.7","cancellationCategory":"MidTurnAbort"}}}
        """, ("@ID@", id.ToString()), ("@SESSION@", SessionId), ("@TOKENS@", tokens.ToString()));

    public static string Answered(string session = SessionId) => JsonSerializer.Serialize(new
    {
        jsonrpc = "2.0", method = "_x.ai/session_notification", @params = new
        {
            sessionId = session, update = new { sessionUpdate = "response_completed", usage = new { input_tokens = 15300, output_tokens = 40, cache_read_input_tokens = 5000 } },
        },
    });

    public static string Filling(long id, long used = 18389, string model = "grok-4.7", int total = 500_000) => Fill("""
        {"jsonrpc":"2.0","id":@ID@,"result":{"result":{"sessionId":"@SESSION@","agentName":"grok-build-plan","model":"@MODEL@","resolvedModelId":null,"turns":4,"turnIndex":1,"context":{"used":@USED@,"total":@TOTAL@,"systemPromptTokens":1390,"toolDefinitionsCount":25,"toolDefinitionsTokens":9154,"compactionCount":0,"messageCount":6,"messageTokens":725,"freeTokens":481611,"usagePct":4,"autoCompactThresholdPercent":85,"usageCategories":[{"label":"Workflows","tokens":116,"detail":"1 workflow"},{"label":"MCP servers","tokens":29,"detail":"1 server"}]}}}}
        """, ("@ID@", id.ToString()), ("@SESSION@", SessionId), ("@MODEL@", model), ("@USED@", used.ToString()), ("@TOTAL@", total.ToString()));

    public static string Fill(string json, params (string Token, string Value)[] values) =>
        values.Aggregate(json.ReplaceLineEndings(""), (text, value) => text.Replace(value.Token, value.Value));

    public static JsonElement Frame(string line) => JsonElement.Parse(line);

    public static JsonElement Sent(Step step, string method)
    {
        var line = Frame(Assert.Single(step.Send));
        Assert.Equal(method, line.GetProperty("method").GetString());
        Assert.Equal("2.0", line.GetProperty("jsonrpc").GetString());
        return line;
    }
}
