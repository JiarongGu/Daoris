using Daoris.Runtime;
using Xunit;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Claude.Tests;

public class CodecTests
{
    const string Sdk = "claude-agent-sdk-python@fbab8c5abe4a/src/claude_agent_sdk/";
    const string Parser = Sdk + "_internal/message_parser.py:";
    const string Query = Sdk + "_internal/query.py:";
    const string Types = Sdk + "types.py:";
    const string Docs = "Claude Code 2.1.346 https://code.claude.com/docs/en/";
    const string Ts = Docs + "agent-sdk/typescript#";
    const string Stream = Docs + "agent-sdk/streaming-output";
    const string Ask = Types + "3190";
    const string Tool = Parser + "178";
    const string Done = Parser + "124";
    const string Result = Ts + "sdkresultmessage";
    const string Inferred = "inferred from ";

    record Line(string Source, string? Wire, params Report[] Expected)
    {
        public Action<Reading>? Check { get; init; }
    }

    static Line Bad(string source, string wire) => new(source, wire, new Malformed(wire))
    {
        Check = read => Assert.Equal(Turning, read.State)
    };

    static Line Refuse(string source, string wire, string id = "q") => new(source, wire, new Malformed(wire))
    {
        Check = read => Assert.True(read.State.Pending[id] is { MustRefuse: true, ToolUseId: null })
    };

    static readonly Protocol Opening = new(2);
    static readonly Protocol Turning = Codec.Read(Opening, """{"type":"system","subtype":"init","session_id":"s","tools":[]}""").State with { Turn = new(7, "start") };
    static readonly Ran Model = new("claude", null, "m", null);
    static readonly Protocol Running = Turning with { Turn = Turning.Turn! with { Evidence = Model } };
    static readonly ActId A = new(2, 7, "a");
    static readonly ActId B = new(2, 7, "b");

    static IEnumerable<(string Name, Protocol Start, Line[] Lines)> Cases()
    {
        const string init = """{"type":"system","subtype":"init","uuid":"i","session_id":"s","model":"default","tools":["Read","Task","mcp__daoris__hand_back"]}""";
        const string unknown = """{"type":"system","subtype":"init","session_id":"s","tools":["NewTool","Agent","Another"]}""";
        var doors = Running.Doors.Add("hand_back", RunDoor.Of("hand_back", new("act.hand_back@1", Configuration.DoorIs.Tool, Configuration.Cell.Allow)));
        yield return ("mark", Opening with { Doors = doors }, [
            new(Ts + "sdksystemmessage", init) { Check = read => Assert.Equal("s", read.Initialized) },
            new(Inferred + Stream, init) { Check = read => Assert.Null(read.Initialized) }
        ]);
        yield return ("warm mark", new Protocol(2, "s") with { Doors = doors }, [
            new(Types + "1660", init.Replace("\"s\"", "\"other\""), new Malformed(init.Replace("\"s\"", "\"other\"")))
                { Check = read => Assert.Null(read.State.SessionId) },
            new(Types + "1660", init) { Check = read => Assert.Equal("s", read.State.SessionId) }
        ]);
        yield return ("inventory", Opening, [
            new(Ts + "sdksystemmessage", unknown, new Malformed(unknown))
                { Check = read => Assert.Equal<string>(["NewTool", "Another"], read.State.UnknownTools) }
        ]);

        const string builtins = Ts + "builtin_tool_names-and-legacy_tool_name_aliases";
        yield return ("known other", Opening, [new(builtins, init.Replace("mcp__daoris__hand_back", "TodoWrite"))]);
        yield return ("unknown door", Opening, [new(builtins, init, new Malformed(init))]);
        var missing = init.Replace("mcp__daoris__hand_back", "Write");
        yield return ("missing door", Opening with { Doors = doors }, [
            new(builtins, missing, new Malformed(missing)) { Check = read => Assert.Equal("hand_back", Assert.Single(read.State.MissingDoors)) }
        ]);
        yield return ("server use", Running, [new(Parser + "194-201", """{"type":"assistant","message":{"model":"m","content":[{"type":"server_tool_use","id":"a","name":"advisor","input":{}},{"type":"text","text":"ok"}]}}""", new Text("ok"))]);
        yield return ("advisor result", Running, [new(Parser + "202-208", """{"type":"assistant","message":{"model":"m","content":[{"type":"advisor_tool_result","tool_use_id":"a","content":{}}]}}""")]);
        yield return ("mirror", Running, [new(Parser + "292-299", """{"type":"system","subtype":"mirror_error","error":"failed"}""")]);
        yield return ("reset", Running, [new(Parser + "384-390", """{"type":"conversation_reset","new_conversation_id":"c","session_id":"s","uuid":"r"}""")]);

        const string delta = """{"type":"stream_event","uuid":"d","session_id":"s","event":{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"hel"}}}""";
        const string text = """{"type":"assistant","uuid":"t","message":{"id":"msg","model":"m","content":[{"type":"text","text":"hello"}]}}""";
        yield return ("stream", Turning, [
            new(Stream, """{"type":"stream_event","session_id":"s","uuid":"s1","event":{"type":"message_start","message":{"model":"m"}}}""", Model),
            new(Stream, delta, new Partial("hel")),
            new(Inferred + Stream, delta),
            new(Stream, text, new Text("hello")),
            new(Inferred + Stream, text),
            new(Parser + "171", """{"type":"assistant","uuid":"t2","message":{"id":"msg","model":"m","content":[{"type":"thinking","thinking":"why","signature":"sig"},{"type":"text","text":"ok"}]}}""",
                new Thought("why"), new Text("ok")),
            new(Stream, """{"type":"stream_event","session_id":"s","uuid":"s2","event":{"type":"message_stop"}}""")
        ]);
        yield return ("refinement", Turning, [
            new(Inferred + Stream, delta, new Ran("claude", null, null, null), new Partial("hel")),
            new(Parser + "210", text, Model, new Text("hello")),
            new(Parser + "210", """{"type":"assistant","message":{"model":"next","content":[]}}""", Model with { Model = "next" })
        ]);
        yield return ("incomplete tool", Running, [
            new(Stream, """{"type":"stream_event","uuid":"1","session_id":"s","event":{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"a","name":"Bash","input":{}}}}"""),
            new(Stream, """{"type":"stream_event","uuid":"2","session_id":"s","event":{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{"}}}"""),
            new(Ts + "sdkassistantmessage", """{"type":"assistant","aborted":true,"message":{"model":"m","content":[{"type":"tool_use","id":"a","name":"Bash","input":{}}]}}"""),
            new(Types + "1982", """{"type":"result","user_message_uuid":"start","subtype":"success","is_error":false,"terminal_reason":"aborted_streaming"}""", new TurnEnded("interrupted"))
        ]);

        foreach (var (name, of) in new (string, ActClass)[] {
            ("Write", ActClass.Write), ("Edit", ActClass.Write), ("NotebookEdit", ActClass.Write),
            ("Bash", ActClass.Run), ("PowerShell", ActClass.Run), ("Monitor", ActClass.Run),
            ("Read", ActClass.Read), ("Glob", ActClass.Read), ("Grep", ActClass.Read),
            ("WebFetch", ActClass.Fetch), ("WebSearch", ActClass.Fetch), ("Agent", ActClass.Helper),
            ("Task", ActClass.Helper), ("mcp__elsewhere__read", ActClass.Other), ("NewTool", ActClass.Other)
        })
            yield return (name, Running, [
                new(Ask, $$$$"""{"type":"control_request","request_id":"q","request":{"subtype":"can_use_tool","tool_use_id":"a","tool_name":"{{{{name}}}}","input":{}}}""",
                    new ActProposed(A, of, null, "{}")) { Check = read => Assert.Equal("a", read.State.Pending["q"].ToolUseId) }
            ]);

        const string uses = """{"type":"assistant","uuid":"tools","message":{"model":"m","content":[{"type":"tool_use","id":"a","name":"Write","input":{"file_path":"note"}},{"type":"tool_use","id":"b","name":"Read","input":{}}]}}""";
        const string ask = """{"type":"control_request","request_id":"q","request":{"subtype":"can_use_tool","tool_use_id":"a","tool_name":"Write","input":{"file_path":"note"}}}""";
        const string results = """{"type":"user","uuid":"done","message":{"content":[{"type":"tool_result","tool_use_id":"b","content":"found"},{"type":"tool_result","tool_use_id":"a","content":"written"}]}}""";
        var write = new ActProposed(A, ActClass.Write, null, """{"file_path":"note"}""");
        const string background = """{"type":"result","origin":{"kind":"task-notification"},"subtype":"success","is_error":false,"user_message_uuid":"job"}""";
        const string merged = """{"type":"result","origin":{"kind":"task-notification"},"subtype":"success","is_error":false,"user_message_uuids":["job","start"]}""";
        yield return ("injected result first", Running, [
            new(Ask, ask, write), new(Types + "1587-1602", background) { Check = read => Assert.True(read.State.Pending.ContainsKey("q")) },
            new(Types + "1991-1997", merged, new TurnEnded("yielded"))
        ]);
        var job = text.Replace("\"uuid\"", "\"user_message_uuid\":\"job\",\"uuid\"");
        yield return ("injected takes prompt", Running, [
            new(Types + "1644", job), new(Ask, ask),
            new(Types + "1991-1997", merged, new TurnEnded("yielded"))
                { Check = read => { Assert.Null(read.State.Injected); Assert.Empty(read.State.Pending); } }
        ]);
        yield return ("unrelated injected result", Running, [
            new(Types + "1644", job), new(Ask, ask),
            new(Types + "1587-1602", background.Replace("job", "another")) { Check = read => Assert.True(read.State.Pending.ContainsKey("q")) }
        ]);
        yield return ("injected alongside root", Running, [
            new(Tool, uses),
            new(Types + "1644-1653", job),
            new(Ask, ask) { Check = read => Assert.Equal(write with { Act = new(2, 8, "a") }, Assert.Single(read.Injected!.Number(8))) },
            new(Types + "1991", background) { Check = read => Assert.Null(read.State.Injected) },
            new(Ask, ask, write)
        ]);
        yield return ("return to root", Running, [
            new(Types + "1644", job),
            new(Types + "1644", """{"type":"assistant","user_message_uuid":"start","message":{"model":"m","content":[]}}"""),
            new(Ask, ask, write), new(Types + "1991", background),
            new(Types + "1998", merged, new TurnEnded("yielded"))
        ]);
        yield return ("injected while idle", Opening, [
            new(Types + "1624-1628", """{"type":"user","uuid":"job","origin":{"kind":"task-notification"},"message":{"content":"hello"}}"""),
            new(Tool, uses), new(Ask, ask) { Check = read => Assert.Equal("a", read.State.Pending["q"].ToolUseId) },
            new(Types + "1991", background)
        ]);
        yield return ("ask while idle", Opening, [
            new(Ask, ask) { Check = read => Assert.Equal("a", read.State.Pending["q"].ToolUseId) }
        ]);
        yield return ("no prompt named", Running, [
            new(Types + "1998-2018", """{"type":"result","subtype":"success","is_error":false,"user_message_uuids":[]}"""),
            new(Types + "1998", """{"type":"result","subtype":"success","is_error":false,"user_message_uuid":"start"}""", new TurnEnded("yielded"))
        ]);
        yield return ("unasked before interrupt", Running, [
            new(Tool, uses),
            new(Types + "1982-1986", """{"type":"result","user_message_uuid":"start","subtype":"success","is_error":true,"terminal_reason":"aborted_tools"}""",
                write, new ActProposed(B, ActClass.Read, null, "{}"), new TurnEnded("interrupted"))
        ]);
        yield return ("held and seen", Running, [
            new(Tool, uses) { Check = read => Assert.False(read.State.Turn!.Open["b"].Held) },
            new(Ask, ask, write) { Check = read => Assert.True(read.State.Turn!.Open["a"].Held) },
            new(Done, results, new ActProposed(B, ActClass.Read, null, "{}"), new ActDone(B, "found"), new ActDone(A, "written"))
                { Check = read => { Assert.Empty(read.State.Turn!.Open); Assert.Empty(read.State.Pending); } },
            new(Inferred + Done, results)
        ]);
        yield return ("ask first", Running, [
            new(Inferred + Ask, ask, write),
            new(Inferred + Tool, uses),
            new(Query + "714", """{"type":"control_cancel_request","request_id":"q"}""") { Check = read => Assert.Empty(read.State.Pending) },
            new(Types + "1982", """{"type":"result","user_message_uuid":"start","subtype":"success","is_error":true,"terminal_reason":"aborted_tools"}""",
                new ActProposed(B, ActClass.Read, null, "{}"), new TurnEnded("interrupted"))
                { Check = read => Assert.Null(read.State.Turn) }
        ]);
        yield return ("cancel and reuse", Running, [
            new(Ask, ask, write),
            new(Query + "714-720", """{"type":"control_cancel_request","request_id":"q"}""")
                { Check = read => Assert.Null(read.State.Turn!.Open["a"].PermissionId) },
            new(Ask, ask.Replace("\"a\"", "\"b\""), write with { Act = B }),
            new(Done, """{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"a"}]}}""", new ActDone(A, ""))
                { Check = read => Assert.Equal("b", read.State.Pending["q"].ToolUseId) }
        ]);
        const string denial = """{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"a","is_error":true,"content":"denied"}]}}""";
        var asked = Codec.Read(Running, ask).State;
        var turn = asked.Turn!;
        var refused = asked with { Turn = turn with { Open = turn.Open.SetItem("a", turn.Open["a"] with { Refused = true }) } };
        yield return ("denied", refused, [
            new(Inferred + Types + "1462-1467", denial) { Check = read => Assert.Empty(read.State.Turn!.Open) }
        ]);
        var unexpected = denial.Replace("true", "false");
        yield return ("success after deny", refused, [new(Types + "1467", unexpected, new Malformed(unexpected))]);
        yield return ("tool error", asked, [new(Parser + "129", denial, new ActDone(A, "denied"))]);
        yield return ("child", Running, [
            new(Docs + "headless#follow-subagent-messages", """{"type":"assistant","parent_tool_use_id":"a","message":{"model":"child","content":[{"type":"text","text":"hidden"},{"type":"tool_use","id":"b","name":"Glob","input":{}}]}}"""),
            new(Types + "1462", """{"type":"user","parent_tool_use_id":"a","message":{"content":[{"type":"tool_result","tool_use_id":"b","content":[{"type":"text","text":"x"}]}]}}""",
                new ActProposed(B, ActClass.Read, null, "{}"), new ActDone(B, """[{"type":"text","text":"x"}]""")),
            new(Inferred + Result, """{"type":"result","parent_tool_use_id":"a","subtype":"success","is_error":false,"usage":{"input_tokens":3,"output_tokens":2}}"""),
            new(Parser + "210", text, new Text("hello"))
        ]);
        const string call = """{"type":"control_request","request_id":"q","request":{"subtype":"mcp_message","server_name":"daoris","message":{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"hand_back","arguments":{"result":"ok"},"_meta":{"claudecode/toolUseId":"a"}}}}}""";
        yield return ("door", Running with { Doors = doors }, [
            new(Docs + "agent-sdk/custom-tools", """{"type":"assistant","message":{"model":"m","content":[{"type":"tool_use","id":"a","name":"mcp__daoris__hand_back","input":{"result":"ok"}}]}}"""),
            new(Inferred + Query + "962", call,
                new ActProposed(A, ActClass.Door, "hand_back", "ok")) { Check = read => Assert.Equal("a", read.State.Pending["q"].ToolUseId) },
            new(Inferred + Done, """{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"a","content":"ok"}]}}""")
        ]);
        yield return ("cancelled door replay", Running with { Doors = doors }, [
            new(Inferred + Query + "962", call, new ActProposed(A, ActClass.Door, "hand_back", "ok")),
            new(Query + "714", """{"type":"control_cancel_request","request_id":"q"}"""),
            Refuse(Inferred + Query + "1083-1088", call)
        ]);
        yield return ("MCP setup", Opening, [
            new(Inferred + Query + "1059", """{"type":"control_request","request_id":"list","request":{"subtype":"mcp_message","server_name":"daoris","message":{"jsonrpc":"2.0","id":1,"method":"tools/list"}}}""")
                { Check = read => Assert.True(read.State.Pending["list"] is { Kind: RequestKind.ListTools, RpcId: { } rpc, MustRefuse: false, ToolUseId: null } && rpc.GetInt32() == 1) }
        ]);

        var offers = Turning.Offers.Add("one", 12).Add("two", 14);
        yield return ("delivery", Turning with { Offers = offers, Awaiting = Turning.Awaiting.Add("stop", Control.Interrupt) }, [
            new(Ts + "sdkusermessagereplay", """{"type":"user","uuid":"one","isReplay":true,"message":{"content":"queued"}}"""),
            new(Types + "1644", """{"type":"assistant","user_message_uuids":["start","one"],"message":{"model":"m","content":[]}}""", Model, new SayTaken(12)),
            new(Ts + "sdkcontrolinterruptresponse", """{"type":"control_response","response":{"subtype":"success","request_id":"stop","response":{"cancelled":["two","foreign"],"still_queued":[]}}}""",
                new SayNotTaken(14)) { Check = read => Assert.Empty(read.State.Offers) }
        ]);
        yield return ("queued", Running with { Offers = offers, Awaiting = Running.Awaiting.Add("q", Control.Interrupt) }, [
            new(Ts + "sdkcontrolinterruptresponse", """{"type":"control_response","response":{"subtype":"success","request_id":"q","response":{"still_queued":["two"]}}}"""),
            new(Types + "2011", """{"type":"result","subtype":"success","is_error":false,"user_message_uuids":["start","one"]}""", new SayTaken(12), new TurnEnded("yielded"))
                { Check = read => Assert.Equal(14, read.State.Offers["two"]) }
        ]);
        yield return ("control replies", Running with { Awaiting = Running.Awaiting.Add("ctx", Control.ContextUsage).Add("stop", Control.Interrupt) }, [
            new(Types + "1084", """{"type":"control_response","response":{"subtype":"success","request_id":"ctx","response":{"totalTokens":310,"maxTokens":1000,"rawMaxTokens":2000}}}""",
                new Fill(310, 1000)) { Check = read => Assert.Equal("stop", Assert.Single(read.State.Awaiting).Key) },
            new(Types + "3284", """{"type":"control_response","response":{"subtype":"error","request_id":"stop","error":"late"}}""")
                { Check = read => Assert.Equal("late", read.Reply!.Error) }
        ]);
        yield return ("context", Running, [
            new(Ts + "sdkcontextusage", """{"type":"assistant","message":{"model":"m","content":[]},"context_usage":{"total_tokens":310,"raw_max_tokens":1000}}""", new Fill(310, 1000)),
            new(Ts + "sdkcompactboundarymessage", """{"type":"system","subtype":"compact_boundary","compact_metadata":{"trigger":"auto","pre_tokens":310}}""", new ProviderCompacted())
        ]);
        const string finish = """{"type":"result","user_message_uuid":"start","uuid":"end","subtype":"success","is_error":false,"terminal_reason":"completed","result":"hello","usage":{"input_tokens":5,"output_tokens":2,"cache_read_input_tokens":100},"modelUsage":{"m":{"inputTokens":99,"contextWindow":1000}}}""";
        yield return ("totals", Running, [
            new(Result, finish, new Usage(5, 2), new TurnEnded("yielded")) { Check = read => Assert.Null(read.State.Turn) },
            new(Inferred + Result, finish) { Check = read => Assert.Null(read.State.Injected) }
        ]);
        yield return ("rejected", Running, [
            new(Types + "2049", """{"type":"rate_limit_event","rate_limit_info":{"status":"allowed_warning"}}"""),
            new(Types + "2049", """{"type":"rate_limit_event","rate_limit_info":{"status":"rejected","resetsAt":1800000000}}""", new LimitHit(Resets: DateTimeOffset.FromUnixTimeSeconds(1800000000))),
            new(Inferred + Result, """{"type":"result","user_message_uuid":"start","subtype":"success","is_error":true,"terminal_reason":"api_error","api_error_status":429}""", new TurnEnded("limited"))
        ]);
        yield return ("blocked", Turning, [
            new(Result, """{"type":"result","user_message_uuid":"start","subtype":"success","is_error":true,"terminal_reason":"blocking_limit"}""", new Ran("claude", null, null, null), new LimitHit(), new TurnEnded("limited"))
        ]);
        yield return ("overflow", Running, [
            new(Result, """{"type":"result","user_message_uuid":"start","subtype":"success","is_error":true,"terminal_reason":"prompt_too_long"}""", new TurnEnded("overflow"))
        ]);
        yield return ("failure", Turning, [
            new(Result, """{"type":"result","user_message_uuid":"start","subtype":"error_during_execution","is_error":true,"errors":["failed","details"]}""", new Ran("claude", null, null, null), TurnEnded.ProviderFailure("failed\ndetails"))
        ]);
        yield return ("API failure", Running, [
            new(Types + "1977", """{"type":"result","user_message_uuid":"start","subtype":"success","is_error":true,"result":"unavailable","api_error_status":529}""", TurnEnded.ProviderFailure("unavailable"))
        ]);
        yield return ("result confirmation", Turning with { Offers = offers }, [
            new(Types + "1998", """{"type":"result","subtype":"success","is_error":false,"user_message_uuid":"start","user_message_uuids":["start","one"]}""",
                new Ran("claude", null, null, null), new SayTaken(12), new TurnEnded("yielded"))
        ]);
        foreach (var changed in new[] { "\"other\"", "7" })
        {
            var replay = text.Replace("\"hello\"", changed);
            yield return ("replay " + changed, Running, [
                new(Parser + "168", text, new Text("hello")), new(Inferred + Parser + "168", replay, new Malformed(replay))
            ]);
        }
        yield return ("forget turn uuids", Running, [
            new(Stream, text, new Text("hello")),
            new(Types + "1982", finish, new Usage(5, 2), new TurnEnded("yielded"))
            {
                Check = read => Assert.Contains(new Text("hello"), Codec.Read(read.State with { Turn = new(8, "next") }, text).Reports)
            }
        ]);
        yield return ("replay with another block", Running, [
            new(Parser + "168", text, new Text("hello")),
            new(Inferred + Parser + "168", """{"type":"assistant","uuid":"t","message":{"id":"msg","model":"m","content":[{"type":"text","text":"hello"},{"type":"text","text":"again"}]}}""", new Text("again"))
        ]);
        yield return ("EOF", Running, [
            new(Query + "1499", null) { Check = read => Assert.True(read.EndOfStream) },
            new(Query + "1499", null) { Check = read => Assert.False(read.EndOfStream) }
        ]);

        yield return ("broken", Turning, [Bad(Docs + "headless", "{?")]);
        yield return ("type", Turning, [Bad("note 42, The recordings and the contract", """{"type":"future"}""")]);
        yield return ("request", Turning, [Refuse(Query + "982", """{"type":"control_request","request_id":"x","request":{"subtype":"future"}}""", "x")]);
        yield return ("unsupported hook", Running, [Refuse(Query + "1000-1010", """{"type":"control_request","request_id":"q","request":{"subtype":"hook_callback"}}""")]);
        yield return ("repeat ask", Running, [new(Ask, ask, write), Refuse(Query + "1000", ask.Replace("\"q\"", "\"r\""), "r")]);
        yield return ("absent door", Running, [Refuse(Query + "1071-1088", call)]);
        yield return ("missing meta", Running with { Doors = doors }, [Refuse(Inferred + Query + "1083", call.Replace("_meta", "missing"))]);
        yield return ("cancel notification", Opening, [Refuse(Query + "976-980", """{"type":"control_request","request_id":"q","request":{"subtype":"mcp_message","server_name":"daoris","message":{"jsonrpc":"2.0","method":"notifications/cancelled"}}}""")]);
        yield return ("response", Turning, [Bad(Types + "3290", """{"type":"control_response","response":{"subtype":"future","request_id":"x"}}""")]);
        yield return ("atomic", Turning, [Bad(Parser + "168", """{"type":"assistant","uuid":"t","message":{"model":"m","content":[{"type":"tool_use","name":"Read","id":"a","input":{}},{"type":"text","text":1}]}}""")]);
        yield return ("bad control", Turning, [Refuse(Ask, """{"type":"control_request","request_id":"q","request":{"subtype":"can_use_tool","tool_name":"Write","input":{}}}""")]);
        yield return ("orphan", Turning, [Bad(Done, """{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"a","content":"?"}]}}""")]);
        yield return ("unknown end", Turning, [Bad(Result, """{"type":"result","subtype":"success","is_error":false,"terminal_reason":"future"}""")]);
        yield return ("bad time", Turning, [Bad(Types + "2049", """{"type":"rate_limit_event","rate_limit_info":{"status":"rejected","resetsAt":9223372036854775807}}""")]);
        yield return ("session", Turning, [Bad(Ts + "sdksystemmessage", """{"type":"result","session_id":"another","subtype":"success","is_error":false}""")]);
        const string dropped = """{"type":"command_lifecycle","command_uuid":"two","state":"discarded"}""";
        const string idle = """{"type":"system","subtype":"session_state_changed","state":"idle"}""";
        var offered = Running with { Offers = offers };
        yield return ("discarded", offered, [
            new(Query + "553-568", dropped),
            new(Types + "2011", """{"type":"result","subtype":"success","is_error":false,"user_message_uuids":["start","one"]}""",
                new SayTaken(12), new SayNotTaken(14), new TurnEnded("yielded"))
        ]);
        yield return ("discard followed by receipt", offered, [
            new(Query + "553-568", dropped),
            new(Types + "1998-2018", """{"type":"result","subtype":"success","is_error":true,"terminal_reason":"aborted_tools","user_message_uuid":"start","user_message_uuids":["start","two"]}""",
                new SayTaken(14), new TurnEnded("interrupted"))
        ]);
        yield return ("failed delivery receipt", offered, [
            new(Types + "1998-2018", """{"type":"result","subtype":"error_during_execution","is_error":true,"user_message_uuids":["start","one"]}""",
                new SayTaken(12), TurnEnded.ProviderFailure("error_during_execution"))
        ]);
        foreach (var status in new[] { "completed", "cancelled" })
            yield return (status + " then idle", offered, [
                new(Query + "564", dropped.Replace("discarded", status)),
                new(Query + "1513-1517", idle, new SayNotTaken(14)) { Check = read => Assert.Equal("one", Assert.Single(read.State.Offers).Key) }
            ]);
        const string started = """{"type":"command_lifecycle","command_uuid":"two","state":"started"}""";
        yield return ("started then cancelled", offered, [
            new(Inferred + Query + "564", started, new Malformed(started)),
            new(Query + "564", dropped.Replace("discarded", "cancelled")),
            new(Query + "1516", idle, new SayNotTaken(14))
        ]);
        yield return ("optional status", Running, [
            new(Types + "2049", """{"type":"rate_limit_event","rate_limit_info":{"status":"rejected"}}""", new LimitHit()),
            new(Types + "1977", """{"type":"result","user_message_uuid":"start","subtype":"error_during_execution","is_error":true,"terminal_reason":"api_error","errors":["unrelated"]}""",
                TurnEnded.ProviderFailure("unrelated"))
        ]);
        yield return ("overage", Running, [
            new(Inferred + Types + "2069", """{"type":"rate_limit_event","rate_limit_info":{"status":"rejected","overageStatus":"allowed"}}"""),
            new(Result, finish, new Usage(5, 2), new TurnEnded("yielded"))
        ]);
        yield return ("unrecognised replay", Running, [
            new(Stream, text, new Text("hello")),
            new("note 42, The recordings and the contract", """{"type":"future","uuid":"t"}""", new Malformed("""{"type":"future","uuid":"t"}"""))
        ]);
        yield return ("replayed tool output", Running, [
            new(Tool, uses),
            new(Done, results, new ActProposed(B, ActClass.Read, null, "{}"), new ActDone(B, "found"), write, new ActDone(A, "written")),
            new(Inferred + Done, """{"type":"user","uuid":"again","message":{"content":[{"type":"tool_result","tool_use_id":"a","content":"written"}]}}""")
        ]);
        yield return ("malformed receipt", Running with { Awaiting = Running.Awaiting.Add("q", Control.Interrupt) }, [
            new(Types + "3278", """{"type":"control_response","response":{"subtype":"success","request_id":"q","response":3}}""",
                new Malformed("""{"type":"control_response","response":{"subtype":"success","request_id":"q","response":3}}"""))
                { Check = read => Assert.True(read.State.Awaiting.ContainsKey("q")) }
        ]);
        yield return ("synthetic error", Turning, [
            new(Inferred + Ts + "sdkassistantmessage", """{"type":"assistant","error":"rate_limit","message":{"model":"<synthetic>","content":[{"type":"text","text":"limited"}]}}""",
                new LimitHit()),
            new(Inferred + Types + "1977", """{"type":"result","user_message_uuid":"start","subtype":"success","is_error":true,"api_error_status":429,"result":"limited"}""", new Ran("claude", null, null, null), new TurnEnded("limited"))
        ]);
        const string collision = """{"type":"assistant","parent_tool_use_id":"c","message":{"model":"child","content":[{"type":"tool_use","id":"b","name":"Read","input":{}}]}}""";
        const string moved = """{"type":"control_request","request_id":"q","request":{"subtype":"can_use_tool","tool_name":"Write","tool_use_id":"a","input":{"file_path":"elsewhere"}}}""";
        var childAsk = ask.Replace("\"tool_name\"", "\"agent_id\":\"child\",\"tool_name\"");
        yield return ("child ask on root", Running, [new(Tool, uses), Refuse(Types + "267-275", childAsk)]);
        yield return ("root observation after child ask", Running, [
            new(Types + "3202", childAsk, write), new(Tool, uses, new Malformed(uses))
        ]);
        yield return ("normalised ask first", Running, [
            new(Inferred + Ask, ask, write), new(Tool, uses.Replace("note", "./note"))
        ]);
        yield return ("conflicting uses", Running, [
            new(Tool, uses),
            new(Inferred + Tool, collision, new Malformed(collision)),
            new(Inferred + Ask, moved, write with { Input = """{"file_path":"elsewhere"}""" })
                { Check = read => Assert.Equal("elsewhere", read.State.Turn!.Open["a"].Input.GetProperty("file_path").GetString()) },
            new(Done, results, new ActProposed(B, ActClass.Read, null, "{}"), new ActDone(B, "found"), new ActDone(A, "written"))
        ]);
        yield return ("door permission", Running with { Doors = doors }, [
            new(Inferred + Ask, """{"type":"control_request","request_id":"p","request":{"subtype":"can_use_tool","tool_use_id":"a","tool_name":"mcp__daoris__hand_back","input":{"result":"ok"}}}""")
                { Check = read => Assert.Equal("a", read.State.Pending["p"].ToolUseId) },
            new(Inferred + Query + "962", call,
                new ActProposed(A, ActClass.Door, "hand_back", "ok"))
        ]);
    }

    public static IEnumerable<object[]> Names() => Cases().Select(row => new object[] { row.Name });

    [Theory, MemberData(nameof(Names))]
    public void Reads_each_line_in_order(string name)
    {
        var (_, state, lines) = Cases().Single(row => row.Name == name);
        foreach (var line in lines)
        {
            var read = Codec.Read(state, line.Wire);
            Assert.True(line.Expected.SequenceEqual(read.Reports),
                $"{line.Source} gave [{string.Join<Report>(", ", read.Reports)}], expected [{string.Join<Report>(", ", line.Expected)}]");
            line.Check?.Invoke(read);
            state = read.State;
        }
    }
}
