using System.Text.Json;
using Daoris.Runtime;
using Daoris.Runtime.Tests;

namespace Daoris.Driver.Claude.Tests;

static partial class Recordings
{
    const string Query = "claude-agent-sdk-python@fbab8c5abe4a _internal/query.py";
    const string Sdk = "@anthropic-ai/claude-agent-sdk@0.3.346 sdk.d.ts";
    const string Inferred = "inferred from note 42";
    public const string Mark = "aaaaaaaa-aaaa-4aaa-aaaa-aaaaaaaaaaaa";
    public static Recording Tape(params Line[] lines) => new("2.1.346", lines);
    public static Line In(string wire, string source = Inferred) => new(Side.In, wire, source);
    public static Line Out(string wire, string source = Inferred) => new(Side.Out, wire, source);
    public static Line Error(string text) => new(Side.Error, text, Inferred);
    public static Line Exit(int code) => new(Side.Exit, code.ToString(), Inferred);

    public static Line Deferred => Out(Ready.Wire.Replace("\"claude_code_version\":\"2.1.346\"", "\"resumes_deferred_tool\":true"));
    public static readonly Line Yield = Out("""{"type":"result","subtype":"success","is_error":false,"terminal_reason":"completed"}""", Sdk);
    public static readonly Line Ran = Out("""{"type":"assistant","message":{"model":"actual","content":[]}}""", Sdk);
    public static Line User(string text = "go", int turn = 1) =>
        In($$$"""{"type":"user","uuid":"$input{{{turn}}}","session_id":"$session","client_composed":true,"parent_tool_use_id":null,"message":{"role":"user","content":"{{{text}}}"}}""");
    public static Line Init(string tools = "") =>
        Out($$"""{"type":"system","subtype":"init","session_id":"$session","tools":[{{tools}}]}""", Sdk);
    public static Line Interrupt(int turn = 1) =>
        In($$$"""{"type":"control_request","request_id":"$stop{{{turn}}}","request":{"subtype":"interrupt"}}""", Query);
    public static Line Mcp(string q, string rpc) =>
        Out($$$"""{"type":"control_request","request_id":"{{{q}}}","request":{"subtype":"mcp_message","server_name":"daoris","message":{{{rpc}}}}}""");
    public static Line Reply(string q, string body, string source = Query) =>
        In($$$"""{"type":"control_response","response":{"subtype":"success","request_id":"{{{q}}}","response":{{{body}}}}}""", source);
    public static Line Answer(string q, string rpc) => Reply(q, $$"""{"mcp_response":{{rpc}}}""", Inferred);
    public static Line Ask(string q, string id, string tool, string input) =>
        Out($$$"""{"type":"control_request","request_id":"{{{q}}}","request":{"subtype":"can_use_tool","tool_use_id":"{{{id}}}","tool_name":"{{{tool}}}","input":{{{input}}}}}""", Query);

    public static Line Empty => Answer(JsonElement.Parse(List.Wire).GetProperty("request_id").GetString()!,
        """{"jsonrpc":"2.0","id":1,"result":{"tools":[]}}""");
    public static readonly Line Call = Mcp("call", """{"jsonrpc":"2.0","method":"tools/call","id":"rpc","params":{"name":"hand_back","arguments":{"result":"built, and the checks pass"},"_meta":{"claudecode/toolUseId":"d"}}}""");

    public static Recording Contract(DriverContract.Scene scene, ActClass? act)
    {
        if (scene == DriverContract.Scene.Cancel) return Tape(Initialize);
        if (scene == DriverContract.Scene.RefusedMark) return Tape(Initialize, Out("{?"), Exit(1));
        if (scene == DriverContract.Scene.Restricted) return Tape();
        Line[] open = [Initialize, .. McpInitialize, Ready, User(), .. Initialized, List, act == ActClass.Door ? Doors : Empty];
        if (scene == DriverContract.Scene.Broken) return Tape([.. open, Init(), Ran, Out("{?"), Exit(17)]);
        if (scene == DriverContract.Scene.Interrupt)
        {
            Line[] Round(int n) => [
                Init(), Ran, Interrupt(n),
                Out($$$$"""{"type":"control_response","response":{"subtype":"success","request_id":"$stop{{{{n}}}}","response":{"still_queued":["$input{{{{n}}}}"]}}}""", Sdk),
                Out("""{"type":"result","subtype":"error_during_execution","is_error":true,"terminal_reason":"aborted_tools"}""", Sdk)
            ];
            return Tape([.. open, .. Round(1), User(turn: 2), .. Round(2)]);
        }
        if (act == ActClass.Door)
            return Tape([.. open, Init("\"mcp__daoris__hand_back\""), Ran,
                Ask("check", "d", "mcp__daoris__hand_back", """{"result":"built, and the checks pass"}"""),
                Reply("check", """{"behavior":"allow","updatedInput":{"result":"built, and the checks pass"}}"""), Call,
                Answer("call", """{"jsonrpc":"2.0","id":"rpc","result":{"content":[{"type":"text","text":"declined for this turn"}],"isError":true}}"""), Yield]);
        if (act == ActClass.Write)
            return Tape([.. open, Init("\"Write\",\"Edit\""), Ran,
                Ask("first", "a", "Write", """{"file_path":"one"}"""),
                Reply("first", """{"behavior":"deny","message":"declined for this turn"}"""),
                Out("""{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"a","is_error":true,"content":"declined for this turn"}]}}"""),
                Out("""{"type":"assistant","message":{"model":"actual","content":[{"type":"tool_use","id":"b","name":"Edit","input":{"file_path":"./two"}}]}}""", Sdk),
                Ask("second", "b", "Edit", """{"file_path":"two"}"""),
                Reply("second", """{"behavior":"allow","updatedInput":{"file_path":"two"}}"""),
                Out("""{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"b","content":"written"}]}}""", Sdk), Yield])
                with { Effects = [new(open.Length + 8, new(1, 1, "b"))] };
        var tool = act switch
        {
            ActClass.Read => "Read", ActClass.Run => "Bash", ActClass.Fetch => "WebFetch",
            ActClass.Helper => "Agent", ActClass.Other => "TodoWrite", _ => throw new ArgumentException()
        };
        if (act == ActClass.Read)
            return Tape([.. open, Init("\"Read\""), Ran,
                Ask("first", "a", tool, """{"file_path":"one"}"""),
                Reply("first", """{"behavior":"allow","updatedInput":{"file_path":"one"}}"""),
                Ask("second", "b", tool, """{"file_path":"two"}"""),
                Reply("second", """{"behavior":"allow","updatedInput":{"file_path":"two"}}"""),
                Out("""{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"b","content":"two"},{"type":"tool_result","tool_use_id":"a","content":"one"}]}}""", Sdk), Yield])
                with { Effects = [new(open.Length + 4, new(1, 1, "a")), new(open.Length + 6, new(1, 1, "b"))] };
        return Tape([.. open, Init($"\"{tool}\""),
            Out($$$"""{"type":"assistant","message":{"model":"actual","content":[{"type":"tool_use","id":"a","name":"{{{tool}}}","input":{}},{"type":"tool_use","id":"b","name":"{{{tool}}}","input":{}}]}}""", Sdk),
            Out("""{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"a","content":"one"},{"type":"tool_result","tool_use_id":"b","content":"two"}]}}""", Sdk), Yield])
            with { Effects = [new(open.Length + 2, new(1, 1, "a")), new(open.Length + 2, new(1, 1, "b"))] };
    }
}
