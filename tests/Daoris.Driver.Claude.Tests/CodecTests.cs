using System.Text.Json;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Runtime.Tests;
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
    const string Declarations = "@anthropic-ai/claude-agent-sdk@0.3.346/sdk.d.ts:";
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

    static Line Bad(string source, string wire) => new(source, wire, new Malformed(wire));

    static Line Broken(string source, string wire) => new(source, wire, new Malformed(wire), new RunEnded("broken launch"));

    static Line Refuse(string source, string wire, string id = "q") => new(source, wire, new Malformed(wire))
    {
        Check = read => Assert.True(read.State.Pending[id] is { MustRefuse: true, ToolUseId: null })
    };

    static readonly Protocol Opening = new(2, "s");
    static readonly Protocol Turning = Opening with { Turn = new(7, "start") };
    static readonly Ran Model = new(7, "claude", null, "m", null);
    static readonly Protocol Running = Turning with { Turn = Turning.Turn! with { Evidence = Model } };
    static readonly ActId A = new(2, 7, "a");
    static readonly ActId B = new(2, 7, "b");

    [Fact]
    public void A_completed_todo_list_reports_steps_without_losing_the_result_when_the_shape_is_unknown()
    {
        Reading Complete(string input)
        {
            var proposed = Codec.Read(Running, Recordings.Ask("q", "a", "TodoWrite", input).Wire);
            return Codec.Read(proposed.State,
                """{"type":"user","uuid":"done","message":{"content":[{"type":"tool_result","tool_use_id":"a","content":"saved"}]}}""");
        }
        var known = Complete("""{"todos":[{"content":"Check","status":"in_progress"}]}""");
        Assert.Equal(new PlanStep("Check", "inProgress"), Assert.Single(Assert.Single(known.Reports.OfType<Progress>()).Steps!));
        var unknown = Complete("""{"todos":[{"title":"Check"}]}""");
        Assert.Equal(new ActDone(A, "saved"), Assert.Single(unknown.Reports));
    }

    [Fact]
    public void A_read_only_run_can_call_its_offered_status_door_but_no_unoffered_door()
    {
        var state = Running with { ReadOnly = true, Doors = Running.Doors.Add("status", DriverContract.Status()) };
        Reading Call(string door) => Codec.Read(state, Recordings.Mcp("call", $$$$"""
            {"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"{{{{door}}}}","_meta":{"claudecode/toolUseId":"a"}}}
            """).Wire);
        Assert.Equal("status", Assert.IsType<ActProposed>(Assert.Single(Call("status").Reports)).Door);
        Assert.Contains("claim", Assert.Single(Call("claim").Reports.OfType<RunEnded>()).Reason);
    }

    [Fact]
    public void Omitted_mcp_arguments_match_an_empty_observed_input_and_still_need_to_pass_the_schema()
    {
        var state = Running with { Doors = Running.Doors.Add("status", DriverContract.Status()).Add("split", DriverContract.Split()) };
        var observed = Codec.Read(state, Recordings.Ask("use", "a", "mcp__daoris__status", "{}").Wire);
        Reading Call(Protocol before, string name) => Codec.Read(before, Recordings.Mcp("call", $$$$"""
            {"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"{{{{name}}}}","_meta":{"claudecode/toolUseId":"a"}}}
            """).Wire);
        Assert.Equal("{}", Assert.IsType<ActProposed>(Assert.Single(Call(observed.State, "status").Reports)).Input);
        Assert.Contains("brief", Call(state, "split").Request!.ArgumentError);
    }

    [Fact]
    public void A_door_with_dots_is_listed_announced_and_called_under_one_name_the_command_line_keeps()
    {
        // Claude Code replaces every character of a tool's name outside A-Z, a-z, 0-9, _ and -.
        var state = Turning with { Doors = Running.Doors.Add("plugin.tidy.search", DriverContract.Status()).Add("status", DriverContract.Status()) };
        var list = Codec.Read(state, Recordings.List.Wire);
        var names = JsonElement.Parse(Codec.Answer(list.Request!, state.Doors)).GetProperty("response").GetProperty("response")
            .GetProperty("mcp_response").GetProperty("result").GetProperty("tools").EnumerateArray()
            .Select(tool => tool.GetProperty("name").GetString()!).ToArray();
        Assert.Equal(["plugin_tidy_search", "status"], names);
        var init = Codec.Read(state, $$"""
            {"type":"system","subtype":"init","session_id":"s","tools":[{{string.Join(',', names.Select(name => $"\"mcp__daoris__{name}\""))}}]}
            """);
        Assert.Empty(init.Reports);
        var call = Codec.Read(init.State, Recordings.Mcp("call", """
            {"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"plugin_tidy_search","_meta":{"claudecode/toolUseId":"a"}}}
            """).Wire);
        Assert.Equal("plugin.tidy.search", Assert.IsType<ActProposed>(Assert.Single(call.Reports)).Door);
    }

    [Fact]
    public void The_served_schema_describes_and_checks_calls_before_proposing_them()
    {
        var state = Running with { Doors = Running.Doors.Add("split", DriverContract.Split()) };
        JsonElement Answer(Reading read) => JsonElement.Parse(Codec.Answer(read.Request!, state.Doors))
            .GetProperty("response").GetProperty("response").GetProperty("mcp_response").GetProperty("result");
        var list = Codec.Read(state, Recordings.List.Wire);
        DriverContract.CheckSplit(Assert.Single(Answer(list).GetProperty("tools").EnumerateArray()));
        Reading Call(string args) => Codec.Read(state, Recordings.Mcp("call", $$$$"""
            {"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"split",
             "arguments":{{{{args}}}},"_meta":{"claudecode/toolUseId":"a"}}}
            """).Wire);
        foreach (var (input, problem) in new[] { ("[]", "object"), ("""{"brief":"build","parts":["one"]}""", "parts") })
        {
            var bad = Call(input);
            Assert.Empty(bad.Reports);
            Assert.True(bad.Request!.MustRefuse);
            var result = Answer(bad);
            Assert.True(result.GetProperty("isError").GetBoolean());
            Assert.Contains(problem, result.GetProperty("content")[0].GetProperty("text").GetString());
        }
        const string raw = """{"brief":"build", "parts":[1,2]}""";
        Assert.Equal(raw, Assert.IsType<ActProposed>(Assert.Single(Call(raw).Reports)).Input);
    }

    // The frames as Claude Code 2.1.280 sends them: each request counts itself, and only the result gives a window, in totals of the whole process.
    const string Opus = "claude-opus-5-6", Wide = Opus + "[1m]", Haiku = "claude-haiku-4-5-20251001";

    static string Counts(int input, int written, int read, int output) =>
        $$"""{"input_tokens":{{input}},"cache_creation_input_tokens":{{written}},"cache_read_input_tokens":{{read}},"output_tokens":{{output}}}""";
    static string Starts(string model, string usage, string parent = "null") =>
        $$$$"""{"type":"stream_event","parent_tool_use_id":{{{{parent}}}},"event":{"type":"message_start","message":{"model":"{{{{model}}}}","usage":{{{{usage}}}}}}}""";
    static string Replies(string model, string usage, string parent = "null") =>
        $$$"""{"type":"assistant","parent_tool_use_id":{{{parent}}},"message":{"model":"{{{model}}}","content":[],"usage":{{{usage}}}}}""";
    static string Stops(string usage) =>
        $$$"""{"type":"stream_event","parent_tool_use_id":null,"event":{"type":"message_delta","delta":{"stop_reason":"end_turn"},"usage":{{{usage}}}}}""";
    static string Ends(string usage, string models) =>
        $$"""{"type":"result","subtype":"success","is_error":false,"terminal_reason":"completed","usage":{{usage}},"modelUsage":{{models}}}""";
    static string Entry(string model, string window, string canonical = Opus) =>
        $$$"""{"{{{model}}}":{"inputTokens":90000,"cacheReadInputTokens":800000,"contextWindow":{{{window}}},"canonicalModel":"{{{canonical}}}"}}""";
    static string Entries(params string[] entries) => "{" + string.Join(',', entries.Select(e => e[1..^1])) + "}";

    static (Protocol State, Report[] Reports) Play(Protocol state, params string[] lines)
    {
        var reports = new List<Report>();
        foreach (var line in lines)
        {
            var read = Codec.Read(state, line);
            reports.AddRange(read.Reports);
            state = read.State;
        }
        return (state, [.. reports]);
    }

    [Fact]
    public void The_window_is_the_replying_models_own_and_holds_the_latest_request_alone()
    {
        const string init = $$"""{"type":"system","subtype":"init","session_id":"s","model":"{{Wide}}","tools":[]}""";
        var models = Entries(Entry(Haiku, "200000", "claude-haiku-4-5"), Entry(Opus, "200000"), Entry(Wide, "1000000"));
        var (state, first) = Play(Turning, init,
            Starts(Opus, Counts(2, 5242, 11514, 16)), Replies(Opus, Counts(2, 5242, 11514, 16)), Stops(Counts(2, 5242, 11514, 82)),
            Starts(Haiku, Counts(9, 0, 70000, 1), "\"a\""), Replies(Haiku, Counts(9, 0, 70000, 5), "\"a\""),
            Starts(Opus, Counts(2, 217, 16756, 16)), Replies(Opus, Counts(2, 217, 16756, 16)), Stops("""{"output_tokens":90}"""),
            Ends(Counts(4, 5459, 28270, 172), models));
        Assert.Equal<Report>([new Ran(7, "claude", null, Opus, null), new Usage(7, 4, 172), new Fill(7, 17065, 1000000, Opus), new TurnEnded(7, "yielded")], first);

        // The window is known now, so the next turn is measured at each request, and its result has nothing to add.
        var (_, second) = Play(state with { Turn = new(8, "next") }, init,
            Starts(Opus, Counts(2, 100, 17000, 1)), Stops(Counts(2, 100, 17000, 40)), Ends(Counts(2, 100, 17000, 40), models));
        Assert.Equal<Report>([new Ran(8, "claude", null, Opus, null), new Fill(8, 17142, 1000000, Opus), new Usage(8, 2, 40), new TurnEnded(8, "yielded")], second);
    }

    public static TheoryData<string, string, int?> Told_windows() => new()
    {
        { "a reply that was not streamed", Entry(Opus, "1000000"), 1000000 },
        { "a name of the service's own", Entry("eu.anthropic." + Opus + "-v1", "1000000"), 1000000 },
        { "only another model", Entry(Haiku, "200000", "claude-haiku-4-5"), null },
        { "two that disagree", Entries(Entry(Opus, "200000"), Entry(Wide, "1000000")), null },
        { "no size", Entry(Opus, "0"), null },
        { "another shape", Entry(Opus, "\"large\""), null },
        { "no models", "[]", null },
    };

    [Theory, MemberData(nameof(Told_windows))]
    public void A_window_nobody_told_for_the_replying_model_is_left_unsaid(string told, string models, int? window)
    {
        var (state, reports) = Play(Turning, Replies(Opus, Counts(3, 20, 100, 7)), Ends(Counts(3, 20, 100, 7), models));
        Assert.True(window == reports.OfType<Fill>().SingleOrDefault()?.Window, told);
        Assert.Equal(new TurnEnded(7, "yielded"), reports[^1]);
        Assert.Null(state.Turn);
    }

    [Fact]
    public void A_count_from_before_a_compaction_no_longer_stands()
    {
        var (_, reports) = Play(Turning, Replies(Opus, Counts(3, 20, 100, 7)),
            """{"type":"system","subtype":"compact_boundary"}""", Ends(Counts(3, 20, 100, 7), Entry(Opus, "1000000")));
        Assert.Equal(new Fill(7, null, 1000000, Opus), Assert.Single(reports.OfType<Fill>()));
        Assert.Contains(new ProviderCompacted(), reports);
    }

    [Fact]
    public void A_window_without_a_request_count_still_belongs_to_the_model_that_replied()
    {
        var (_, reports) = Play(Turning, Replies(Opus, "{}"), Ends(Counts(4, 0, 300, 10), Entry(Opus, "480000")));
        Assert.Equal(new Fill(7, null, 480000, Opus), Assert.Single(reports.OfType<Fill>()));
    }

    // SDKControlGetContextUsageResponse of @anthropic-ai/claude-agent-sdk@0.3.356 sdk.d.ts:4841. Its window can be a smaller one it would compact at.
    const string Service = "eu.anthropic." + Opus + "-v1";
    const string Rows = """
        {"id":"system_prompt","name":"System prompt","tokens":3100,"kind":"used"},{"id":"mcp_tools","name":"MCP tools","tokens":0,"kind":"used"},
        {"id":"system_tools_deferred","name":"System tools (deferred)","tokens":8400,"isDeferred":true,"kind":"deferred"},
        {"id":"messages","name":"Messages","tokens":11900.4,"kind":"used"},{"id":"compact_buffer","name":"Compact buffer","tokens":3000,"kind":"buffer"},
        {"id":"free_space","name":"Free space","tokens":173600,"kind":"free"}
        """;
    static string Parts(string rows = Rows, string model = Wide) =>
        $$$$"""{"type":"control_response","response":{"subtype":"success","request_id":"c","response":{"model":"{{{{model}}}}","totalTokens":15000,"rawMaxTokens":200000,"categories":[{{{{rows}}}}]}}}""";

    static Reading Over(Protocol state, string version = "2.1.356", string window = "1000000")
    {
        var init = $$"""{"type":"system","subtype":"init","session_id":"s","model":"{{Wide}}","claude_code_version":"{{version}}","tools":[]}""";
        (state, _) = Play(state, init, Replies(Opus, Counts(2, 5242, 11514, 82)));
        var end = Codec.Read(state, Ends(Counts(2, 5242, 11514, 82), Entries(Entry(Opus, window), Entry(Service, window))));
        Assert.Equal(new TurnEnded(state.Turn!.Number, "yielded"), end.Reports[^1]);
        return end;
    }

    // The question is in hand under the id the run gave it.
    static Protocol Asked(Protocol state, string id = "c")
    {
        var end = Over(state);
        return end.State with { Awaiting = end.State.Awaiting.Add(id, Assert.IsType<Control.Context>(end.Asks)) };
    }

    [Theory]
    [InlineData(Wide)]
    [InlineData(Service)]
    public void The_parts_told_after_a_turn_stand_beside_its_own_count_and_window(string model)
    {
        var fill = Assert.IsType<Fill>(Assert.Single(Codec.Read(Asked(Turning), Parts(model: model)).Reports));
        Assert.Equal(new Fill(7, 16840, 1000000, Opus), fill with { Categories = null });
        Assert.Equal<ContextCategory>([new("System prompt", 3100, "system_prompt"),
            new("System tools (deferred)", 8400, "system_tools_deferred", true), new("Messages", 11900, "messages")], fill.Categories!.Value);
    }

    [Theory]
    [InlineData("the next turn is open")]
    [InlineData("a later turn is over")]
    [InlineData("the context was compacted")]
    [InlineData("another model")]
    [InlineData("a row of an unknown kind")]
    [InlineData("a row without a size")]
    [InlineData("no rows")]
    [InlineData("another shape")]
    [InlineData("a refusal")]
    public void Parts_that_are_not_surely_of_the_context_at_rest_are_left_unsaid(string why)
    {
        var state = Asked(Turning);
        state = why switch
        {
            "the next turn is open" => state with { Turn = new(8, "next") },
            "a later turn is over" => Asked(state with { Turn = new(8, "next") }, "d"),
            "the context was compacted" => Play(state, """{"type":"system","subtype":"compact_boundary"}""").State,
            _ => state,
        };
        var read = Codec.Read(state, why switch
        {
            "another model" => Parts(model: Haiku),
            "a row of an unknown kind" => Parts(Rows.Replace("\"free\"", "\"future\"")),
            "a row without a size" => Parts(Rows.Replace("173600", "null")),
            "no rows" => Parts(""),
            "another shape" => Parts("3"),
            "a refusal" => """{"type":"control_response","response":{"subtype":"error","request_id":"c","error":"unknown request"}}""",
            _ => Parts(),
        });
        Assert.Empty(read.Reports);
        Assert.Null(read.ControlError);
        Assert.Equal(state.Turn, read.State.Turn);
        Assert.DoesNotContain("c", read.State.Awaiting.Keys);
    }

    [Theory]
    [InlineData("2.1.303", "1000000")]   // Holds the next message until it has answered.
    [InlineData("future", "1000000")]
    [InlineData("2.1.356", "0")]         // No window to set the parts against.
    public void The_parts_are_asked_only_of_a_program_that_answers_beside_its_work(string version, string window) =>
        Assert.Null(Over(Turning, version, window).Asks);

    static ActAbout About(Deed does, string tool, string? subject = null) => new(does, subject) { Tool = tool };

    public static TheoryData<string, string, ActAbout, FileLocation[]> Told() => new()
    {
        { "Read", """{"file_path":"src/a.cs","offset":40}""", About(Deed.Read, "Read"), [new("src/a.cs", 40)] },
        { "Grep", """{"pattern":"Tail\\(","path":"src"}""", About(Deed.Search, "Grep", @"Tail\(") with { Within = "src" }, [] },
        { "Glob", """{"pattern":"**/*.cs"}""", About(Deed.List, "Glob", "**/*.cs"), [] },
        { "Bash", """{"command":"dotnet test","description":"Run the tests"}""", About(Deed.Run, "Bash", "dotnet test") with { Note = "Run the tests" }, [] },
        { "Edit", """{"file_path":"a.cs","old_string":"one\ntwo\n","new_string":"one\n2\n"}""", About(Deed.Edit, "Edit"),
            [new("a.cs") { Patch = " one\n-two\n+2" }] },
        { "Write", """{"file_path":"b.md","content":"x\ny\n"}""", About(Deed.Write, "Write"), [new("b.md") { Patch = "+x\n+y" }] },
        { "WebFetch", """{"url":"https://example.org/frost","prompt":"Read the dates"}""",
            About(Deed.Fetch, "WebFetch", "https://example.org/frost") with { Note = "Read the dates" }, [] },
        { "WebSearch", """{"query":"frost dates"}""", About(Deed.WebSearch, "WebSearch", "frost dates"), [] },
        { "Agent", """{"description":"Check the log","prompt":"Read all of it","subagent_type":"Explore"}""", About(Deed.Delegate, "Agent", "Check the log"), [] },
        { "TodoWrite", """{"todos":[{"content":"Check","status":"pending"}]}""", About(Deed.Plan, "TodoWrite"), [] },
        { "mcp__garden__water", """{"litres":3,"bed":"north"}""", About(Deed.Other, "garden/water", "north") with { Service = true }, [] },
    };

    [Theory, MemberData(nameof(Told))]
    public void A_call_says_what_it_does_and_to_what_beside_its_raw_input(string tool, string input, ActAbout about, FileLocation[] files)
    {
        var act = Assert.IsType<ActProposed>(Assert.Single(Codec.Read(Running, Recordings.Ask("q", "a", tool, input).Wire).Reports));
        Assert.Equal(input, act.Input);
        Assert.Equal(about, act.About);
        Assert.Equal(files, act.Files ?? []);
    }

    [Fact]
    public void A_result_is_the_words_in_its_blocks_and_never_the_bytes_of_a_picture()
    {
        var asked = Codec.Read(Running, Recordings.Ask("q", "a", "Read", """{"file_path":"plan.png"}""").Wire);
        var done = Assert.IsType<ActDone>(Assert.Single(Codec.Read(asked.State, """
            {"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"a","content":[{"type":"text","text":"The plan"},
             {"type":"image","source":{"type":"base64","media_type":"image/png","data":"AAAABBBBCCCC"}},{"type":"text","text":"two beds"}]}]}}
            """.ReplaceLineEndings("")).Reports));
        Assert.Equal(["The plan", "two beds"], done.Result.Split('\n').Where(line => !line.Contains("image/png")));
        Assert.Contains("image/png", done.Result);
        Assert.DoesNotContain("AAAA", done.Result);
        Assert.False(done.Failed);
    }

    static IEnumerable<(string Name, Protocol Start, Line[] Lines)> Cases()
    {
        const string init = """{"type":"system","subtype":"init","uuid":"i","session_id":"s","model":"default","tools":["Read","Task","mcp__daoris__hand_back"]}""";
        const string unknown = """{"type":"system","subtype":"init","session_id":"s","tools":["NewTool","Agent","Another"]}""";
        var doors = Running.Doors.Add("hand_back", RunDoor.Of("hand_back", new("act.hand_back@1", Configuration.DoorIs.Tool, Configuration.Cell.Allow)));
        var open = System.Text.Json.JsonElement.Parse(Recordings.Initialize.Wire).GetProperty("request_id").GetString()!;
        var opening = Opening with { Awaiting = Opening.Awaiting.Add(open, new Control.Initialize()) };
        yield return ("opening and idle limits", opening, [
            new(Recordings.Ready.Source, Recordings.Ready.Wire) { Check = read => Assert.Equal("s", read.Initialized) },
            new(Types + "2049", """{"type":"rate_limit_event","rate_limit_info":{"status":"allowed"}}""", new Quota("allowed")),
            new(Types + "2049", """{"type":"rate_limit_event","rate_limit_info":{"status":"rejected"}}""", new Quota("rejected", Blocks: true), new LimitHit())
        ]);
        yield return ("initialize error", opening, [
            new(Types + "3284", $$$"""{"type":"control_response","response":{"request_id":"{{{open}}}","subtype":"error","error":"failed"}}""")
                { Check = read => Assert.Null(read.Initialized) }
        ]);
        yield return ("init while idle", Opening with { Doors = doors }, [Broken(Query + "118-131", init)]);
        yield return ("first init", Turning with { Doors = doors }, [
            new(Query + "118-131", init) { Check = read => Assert.Null(read.Initialized) }
        ]);
        yield return ("wrong mark", Turning with { Doors = doors }, [Broken(Types + "1660", init.Replace("\"s\"", "\"other\""))]);
        const string run1219 = "Claude Code 2.1.352, real run 12-19";
        yield return ("inventory with unknown tools", Turning, [new(run1219, unknown)]);
        yield return ("unknown tool beside a turn starter", Turning, [Broken(run1219, unknown.Replace("Another", "CronCreate"))]);
        yield return ("unknown tool without the offered door", Turning with { Doors = doors }, [Bad(run1219, unknown)]);
        foreach (var subtype in new[] { "commands_changed", "thinking_tokens", "vcs_state_changed" })
            yield return (subtype, Running, [new(run1219, $$"""{"type":"system","subtype":"{{subtype}}","session_id":"s"}""")]);
        var input = Recordings.FirstInput.GetProperty("uuid").GetString()!;
        var captured = new Protocol(2, Recordings.FirstLimit.Arguments.Last()) { Turn = new(1, input), Doors = doors };
        foreach (var row in new[] { Recordings.Inventory, Recordings.Requesting })
            yield return (row.Source, captured, [
                new(row.Source, row.Wire, new Ran(1, "claude", null, null, null)),
                Broken(Inferred + row.Source, row.Wire.Replace(input, "foreign"))
            ]);
        yield return ("stamped inventory with an unknown tool", captured, [
            new(run1219, Recordings.Inventory.Wire.Replace("\"tools\":[", "\"tools\":[\"SavePlugin\","), new Ran(1, "claude", null, null, null))
        ]);
        const string heartbeat = """{"type":"tool_progress","session_id":"s","tool_use_id":"b","parent_tool_use_id":"a","tool_name":"Bash","elapsed_time_seconds":12,"heartbeat":true}""";
        yield return ("tool heartbeat", Running, [
            new("desktop run, CLI 2.1.355", heartbeat) { Check = read => Assert.Equal(Running, read.State) }
        ]);
        const string lifecycle = """{"type":"command_lifecycle","session_id":"s","command_uuid":"start","state":"completed"}""";
        foreach (var state in new[] { Turning, Opening })
            yield return ("command lifecycle " + (state.Turn == null ? "after result" : "during turn"), state, [
                new(Query + "1428", lifecycle) { Check = read => Assert.Equal(state, read.State) }
            ]);

        const string builtins = Ts + "builtin_tool_names-and-legacy_tool_name_aliases";
        foreach (var starter in new[] { "ProposeGoal", "CronCreate" })
            yield return ("init with " + starter, Turning, [Broken(builtins, init.Replace("mcp__daoris__hand_back", starter))]);
        yield return ("known other", Turning, [new(builtins, init.Replace("mcp__daoris__hand_back", "TodoWrite"))]);
        yield return ("unknown door", Turning, [Bad(builtins, init)]);
        var missing = init.Replace("mcp__daoris__hand_back", "Write");
        yield return ("missing door", Turning with { Doors = doors }, [Bad(builtins, missing)]);
        yield return ("server use", Running, [new(Parser + "194-201", """{"type":"assistant","message":{"model":"m","content":[{"type":"server_tool_use","id":"a","name":"advisor","input":{}},{"type":"text","text":"ok"}]}}""", new Text(7, "ok"))]);
        yield return ("advisor result", Running, [new(Parser + "202-208", """{"type":"assistant","message":{"model":"m","content":[{"type":"advisor_tool_result","tool_use_id":"a","content":{}}]}}""")]);
        yield return ("mirror", Running, [new(Parser + "292-299", """{"type":"system","subtype":"mirror_error","error":"failed"}""")]);
        const string reset = """{"type":"conversation_reset","new_conversation_id":"c","session_id":"s","uuid":"r"}""";
        const string delta = """{"type":"stream_event","uuid":"d","session_id":"s","event":{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"hel"}}}""";
        const string text = """{"type":"assistant","uuid":"t","message":{"id":"msg","model":"m","content":[{"type":"text","text":"hello"}]}}""";
        const string extended = """{"type":"assistant","uuid":"t","message":{"id":"msg","model":"m","content":[{"type":"text","text":"hello"},{"type":"text","text":"again"}]}}""";
        yield return ("stream", Turning, [
            new(Stream, """{"type":"stream_event","session_id":"s","uuid":"s1","event":{"type":"message_start","message":{"model":"m"}}}""", Model),
            new(Stream, delta, new Partial(7, "hel")),
            new(Stream, delta.Replace("\"d\"", "\"next\""), new Partial(7, "hel")),
            new(Inferred + Stream, delta),
            new(Stream, text, new Text(7, "hello")),
            new(Inferred + Stream, text),
            Bad("note 42, The recordings and the contract", """{"type":"future","uuid":"t"}"""),
            new(Inferred + Parser + "168", extended, new Text(7, "again")),
            new(Parser + "171", """{"type":"assistant","uuid":"t2","message":{"id":"msg","model":"m","content":[{"type":"thinking","thinking":"why","signature":"sig"},{"type":"text","text":"ok"}]}}""",
                new Thought(7, "why"), new Text(7, "ok")),
            new(Stream, """{"type":"stream_event","session_id":"s","uuid":"s2","event":{"type":"message_stop"}}""")
        ]);
        foreach (var first in new[] { delta, delta.Replace("\"uuid\"", "\"user_message_uuid\":\"start\",\"uuid\"") })
            yield return (first == delta ? "refinement" : "stamped refinement", Turning, [
                new(Inferred + Types + "2028-2038", first, new Ran(7, "claude", null, null, null), new Partial(7, "hel")),
                new(Parser + "210", text, Model, new Text(7, "hello")),
                new(Parser + "210", """{"type":"assistant","message":{"model":"next","content":[]}}""", Model with { Model = "next" })
            ]);
        yield return ("incomplete tool", Running, [
            new(Stream, """{"type":"stream_event","uuid":"1","session_id":"s","event":{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"a","name":"Bash","input":{}}}}""")
                { Check = read => Assert.Equal(Running, read.State) },
            new(Stream, """{"type":"stream_event","uuid":"2","session_id":"s","event":{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{"}}}"""),
            new(Ts + "sdkassistantmessage", """{"type":"assistant","aborted":true,"message":{"model":"m","content":[{"type":"tool_use","id":"a","name":"Bash","input":{}}]}}"""),
            new(Types + "1982", """{"type":"result","user_message_uuid":"start","subtype":"success","is_error":false,"terminal_reason":"aborted_streaming"}""", new TurnEnded(7, "interrupted"))
        ]);

        foreach (var (name, of) in new (string, ActClass)[] {
            ("Write", ActClass.Write), ("Bash", ActClass.Run), ("Read", ActClass.Read),
            ("WebFetch", ActClass.Fetch), ("Agent", ActClass.Helper), ("NewTool", ActClass.Other)
        })
            yield return (name, Running, [
                new(Ask, $$$$"""{"type":"control_request","request_id":"q","request":{"subtype":"can_use_tool","tool_use_id":"a","tool_name":"{{{{name}}}}","input":{}}}""",
                    new ActProposed(A, of, null, "{}") { NeedsDecision = true }) { Check = read => Assert.Equal("a", read.State.Pending["q"].ToolUseId) }
            ]);

        const string uses = """{"type":"assistant","uuid":"tools","message":{"model":"m","content":[{"type":"tool_use","id":"a","name":"Write","input":{"file_path":"note"}},{"type":"tool_use","id":"b","name":"Read","input":{}}]}}""";
        const string ask = """{"type":"control_request","request_id":"q","request":{"subtype":"can_use_tool","tool_use_id":"a","tool_name":"Write","input":{"file_path":"note"}}}""";
        yield return ("turn starter ask", Running, [Broken(Ask, ask.Replace("Write", "Monitor"))]);
        yield return ("cross-session ask", Running, [Broken(Ask, ask.Replace("Write", "SendMessage"))]);
        yield return ("unasked worktree", Running, [Broken(Tool, uses.Replace("Write", "EnterWorktree"))]);
        yield return ("isolated helper", Running, [Broken(Ask, ask.Replace("Write", "Task").Replace("\"file_path\":\"note\"", "\"isolation\":\"worktree\""))]);
        const string results = """{"type":"user","uuid":"done","message":{"content":[{"type":"tool_result","tool_use_id":"b","content":"found"},{"type":"tool_result","tool_use_id":"a","content":"written"}]}}""";
        var write = new ActProposed(A, ActClass.Write, null, """{"file_path":"note"}""") { Files = [new("note")] };
        // An act that asked waits for its decision. One only seen going ahead does not.
        var held = write with { NeedsDecision = true };
        const string unstamped = """{"type":"result","subtype":"success","is_error":false}""";
        const string foreign = """{"type":"result","subtype":"success","is_error":false,"user_message_uuids":["job"]}""";
        yield return ("foreign input", Running, [
            new(Stream, text, new Text(7, "hello")),
            Broken(Types + "1644", text.Replace("\"uuid\"", "\"user_message_uuid\":\"job\",\"uuid\""))
        ]);
        yield return ("foreign result", Running, [Broken(Types + "1998", foreign)]);
        yield return ("automatic resume", Turning, [Broken(Declarations + "6753-6755",
            """{"type":"result","resume_reason":"interrupted_turn","subtype":"success","is_error":false}""")]);
        yield return ("injected result", Running, [
            Broken(Types + "1991-1997", """{"type":"result","origin":{"kind":"task-notification"},"user_message_uuid":"start","subtype":"success","is_error":false}"""),
            new(Ask, ask) { Check = read => Assert.Null(read.Request) }, new(Result, unstamped)
        ]);
        yield return ("nonhuman", Turning, [Broken(Types + "1624-1628", """{"type":"user","origin":{"kind":"task-notification"},"message":{"content":"job"}}""")]);
        yield return ("human result", Running, [new(Query + "134-143", """{"type":"result","origin":{"kind":"human"},"subtype":"success","is_error":false}""", new TurnEnded(7, "yielded"))]);
        foreach (var (name, wire) in new[] { ("assistant", text), ("stream", delta), ("result", unstamped) })
            yield return (name + " while idle", Opening, [Broken("note 41, The driver interface", wire)]);
        yield return ("ask while idle", Opening, [Broken(Ask, ask)]);
        yield return ("missing input on error", Turning, [
            new(Types + "2011-2018", """{"type":"result","subtype":"error_during_execution","is_error":true}""", TurnEnded.ProviderFailure(7, "error_during_execution"))
        ]);
        yield return ("unasked before interrupt", Running, [
            new(Tool, uses),
            new(Types + "2011-2018", """{"type":"result","user_message_uuids":[],"subtype":"success","is_error":true,"terminal_reason":"aborted_tools"}""",
                write, new ActProposed(B, ActClass.Read, null, "{}"), new TurnEnded(7, "interrupted"))
        ]);
        var moved = ask.Replace("note", "elsewhere");
        yield return ("held and seen", Running, [
            new(Tool, uses),
            Bad(Inferred + Tool, """{"type":"assistant","parent_tool_use_id":"c","message":{"model":"child","content":[{"type":"tool_use","id":"b","name":"Read","input":{}}]}}"""),
            new(Inferred + Ask, moved, held with { Input = """{"file_path":"elsewhere"}""", Files = [new("elsewhere")] })
                { Check = read => Assert.Equal("elsewhere", read.State.Turn!.Open["a"].Input.GetProperty("file_path").GetString()) },
            new(Done, results, new ActProposed(B, ActClass.Read, null, "{}"), new ActDone(B, "found"), new ActDone(A, "written"))
                { Check = read => { Assert.Empty(read.State.Turn!.Open); Assert.Empty(read.State.Pending); } },
            new(Inferred + Done, results)
        ]);
        yield return ("ask first", Running, [
            new(Inferred + Ask, ask, held),
            new(Inferred + Tool, uses.Replace("note", "./note")),
            new(Query + "714", """{"type":"control_cancel_request","request_id":"q"}""") { Check = read => Assert.Empty(read.State.Pending) },
            new(Types + "1982", """{"type":"result","user_message_uuid":"start","subtype":"success","is_error":true,"terminal_reason":"aborted_tools"}""",
                new ActProposed(B, ActClass.Read, null, "{}"), new TurnEnded(7, "interrupted"))
                { Check = read => Assert.Null(read.State.Turn) }
        ]);
        yield return ("cancel and reuse", Running, [
            new(Ask, ask, held),
            new(Query + "714-720", """{"type":"control_cancel_request","request_id":"q"}"""),
            new(Ask, ask.Replace("\"a\"", "\"b\""), held with { Act = B }),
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
        yield return ("success after deny", refused, [Bad(Types + "1467", denial.Replace("true", "false"))]);
        yield return ("tool error", asked, [new(Parser + "129", denial, new ActDone(A, "denied") { Failed = true })]);
        yield return ("child", Running, [
            new(Docs + "headless#follow-subagent-messages", """{"type":"assistant","parent_tool_use_id":"a","message":{"model":"child","content":[{"type":"text","text":"hidden"},{"type":"tool_use","id":"b","name":"Glob","input":{}}]}}"""),
            new(Types + "1462", """{"type":"user","parent_tool_use_id":"a","message":{"content":[{"type":"tool_result","tool_use_id":"b","content":[{"type":"text","text":"x"}]}]}}""",
                new ActProposed(B, ActClass.Read, null, "{}"), new ActDone(B, "x")),
            new(Inferred + Result, """{"type":"result","parent_tool_use_id":"a","user_message_uuid":"start","subtype":"success","is_error":false,"usage":{"input_tokens":3,"output_tokens":2}}"""),
            new(Parser + "210", text, new Text(7, "hello"))
        ]);
        const string call = """{"type":"control_request","request_id":"q","request":{"subtype":"mcp_message","server_name":"daoris","message":{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"hand_back","arguments":{"result":"ok"},"_meta":{"claudecode/toolUseId":"a"}}}}}""";
        var proposal = new Line(Inferred + Query + "962", call, new ActProposed(A, ActClass.Door, "hand_back", "ok"))
            { Check = read => Assert.Equal("a", read.State.Pending["q"].ToolUseId) };
        yield return ("door", Running with { Doors = doors }, [
            new(Docs + "agent-sdk/custom-tools", """{"type":"assistant","message":{"model":"m","content":[{"type":"tool_use","id":"a","name":"mcp__daoris__hand_back","input":{"result":"ok"}}]}}"""),
            new(Inferred + Ask, """{"type":"control_request","request_id":"p","request":{"subtype":"can_use_tool","tool_use_id":"a","tool_name":"mcp__daoris__hand_back","input":{"result":"ok"}}}""")
                { Check = read => Assert.Equal("a", read.State.Pending["p"].ToolUseId) },
            proposal,
            new(Inferred + Done, """{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"a","content":"ok"}]}}""")
        ]);
        yield return ("cancelled door replay", Running with { Doors = doors }, [
            proposal,
            new(Query + "714", """{"type":"control_cancel_request","request_id":"q"}"""),
            Refuse(Inferred + Query + "1083-1088", call)
        ]);
        yield return ("MCP list after first input", captured, [
            new(Recordings.List.Source, Recordings.List.Wire)
                { Check = read => Assert.True(read.Request is { Kind: RequestKind.Mcp, Rpc: { Method: "tools/list", Id: { } rpc }, MustRefuse: false, ToolUseId: null } && rpc.GetInt32() == 1) },
            new(Query + "976-980", """{"type":"control_request","request_id":"q","request":{"subtype":"mcp_message","server_name":"daoris","message":{"jsonrpc":"2.0","method":"notifications/cancelled","params":{"requestId":4}}}}""")
                { Check = read => Assert.True(read.Request is { Kind: RequestKind.Mcp, Rpc: { Notice: true, Id: null }, MustRefuse: false }) }
        ]);

        var stopping = Turning with { Awaiting = Turning.Awaiting.Add("q", new Control.Interrupt("start")) };
        const string receipt = """{"type":"control_response","response":{"subtype":"success","request_id":"q","response":{"still_queued":["start"]}}}""";
        yield return ("interrupt before first turn", stopping, [
            Bad(Types + "3278", """{"type":"control_response","response":{"subtype":"success","request_id":"q","response":3}}"""),
            new(Ts + "sdkcontrolinterruptresponse", receipt),
            new(Types + "2011-2018", """{"type":"result","subtype":"error_during_execution","is_error":true,"terminal_reason":"aborted_streaming","queued_turn_count":0}""", new TurnEnded(7, "interrupted"))
        ]);
        yield return ("foreign queue", stopping, [Broken(Ts + "sdkcontrolinterruptresponse", receipt.Replace("start", "other"))]);
        yield return ("late receipt naming the next input", stopping with { Turn = new(8, "next") },
            [Broken(Ts + "sdkcontrolinterruptresponse", receipt.Replace("start", "next"))]);
        yield return ("merged input", Turning, [Broken(Types + "2011", foreign.Replace("\"job\"", "\"start\",\"job\""))]);
        yield return ("compaction", Running, [
            new(Ts + "sdkcompactboundarymessage", """{"type":"system","subtype":"compact_boundary","compact_metadata":{"trigger":"auto","pre_tokens":310}}""", new ProviderCompacted())
        ]);
        const string finish = """{"type":"result","user_message_uuid":"start","uuid":"end","subtype":"success","is_error":false,"terminal_reason":"completed","result":"hello","usage":{"input_tokens":5,"output_tokens":2,"cache_read_input_tokens":100},"modelUsage":{"m":{"inputTokens":99,"contextWindow":1000}}}""";
        // The window comes with the result, and nothing here counted the request.
        var window = new Fill(7, null, 1000, "m");
        yield return ("reset", Running, [
            Broken(Ts + "sdkconversationresetmessage", reset), new(Stream, text)
        ]);
        var badUsage = finish.Replace("input_tokens", "missing");
        yield return ("reported cost", Running, [
            new(Result, finish.Replace("\"usage\"", "\"total_cost_usd\":0.01230,\"usage\""),
                new Usage(7, 5, 2) { Cost = new("0.01230", "USD") }, window, new TurnEnded(7, "yielded"))
        ]);
        yield return ("bad usage", Running, [
            new(Inferred + Result, badUsage, new Malformed(badUsage), window, new TurnEnded(7, "yielded")) { Check = read => Assert.Null(read.State.Turn) }
        ]);
        yield return ("totals", Running, [
            new(Stream, text, new Text(7, "hello")),
            new(Inferred + Types + "2069", """{"type":"rate_limit_event","rate_limit_info":{"status":"rejected","overageStatus":"allowed"}}""",
                new Quota("rejected", Overage: "allowed")),
            new(Result, finish, new Usage(7, 5, 2), window, new TurnEnded(7, "yielded"))
                { Check = read => Assert.Contains(new Text(8, "hello"), Codec.Read(read.State with { Turn = new(8, "next") }, text).Reports) },
            new(Inferred + Result, finish),
            Broken(Types + "1991-1997", finish.Replace("\"uuid\"", "\"origin\":{\"kind\":\"channel\"},\"uuid\""))
        ]);
        yield return ("rejected", Running, [
            new(Types + "2049", """{"type":"rate_limit_event","rate_limit_info":{"status":"allowed_warning","utilization":0.85,"rateLimitType":"five_hour"}}""",
                new Quota("allowed_warning", Utilization: 0.85, Window: "five_hour") { Period = new(300) }),
            new(Inferred + Types + "2049", """{"type":"rate_limit_event","rate_limit_info":{"status":"allowed","rateLimitType":"seven_day_opus"}}""",
                new Quota("allowed", Window: "seven_day_opus") { Period = new(10080, Model: "opus") }),
            new(Types + "2049", """{"type":"rate_limit_event","rate_limit_info":{"status":"rejected","resetsAt":1800000000}}""",
                new Quota("rejected", DateTimeOffset.FromUnixTimeSeconds(1800000000), Blocks: true), new LimitHit(Resets: DateTimeOffset.FromUnixTimeSeconds(1800000000))),
            new(Inferred + Recordings.ApiError.Source, """{"type":"result","user_message_uuid":"start","subtype":"success","is_error":true,"terminal_reason":"api_error","api_error_status":429}""", new TurnEnded(7, "limited"))
        ]);
        yield return ("captured rejection", captured, [
            new(Recordings.Rejected.Source, Recordings.Rejected.Wire, new Quota("rejected", DateTimeOffset.FromUnixTimeSeconds(1797660000), "rejected", Blocks: true),
                new LimitHit(Resets: DateTimeOffset.FromUnixTimeSeconds(1797660000))),
            new(Recordings.Synthetic.Source, Recordings.Synthetic.Wire, new Ran(1, "claude", null, null, null)),
            new(Recordings.ApiError.Source, Recordings.ApiError.Wire, new Usage(1, 0, 0), new TurnEnded(1, "limited"))
        ]);
        // One is the account's window. The other is a context too long to send, which says nothing about the account.
        foreach (var (reason, ends) in new (string, Report[])[]
        {
            ("five_hour_line_reached", [new LimitHit(), new TurnEnded(7, "limited")]),
            ("blocking_limit", [new TurnEnded(7, "overflow")]),
        })
            yield return (reason, Turning, [
                new(Declarations + "11208",
                    $$"""{"type":"result","user_message_uuids":["start"],"subtype":"success","is_error":true,"terminal_reason":"{{reason}}"}""",
                    [new Ran(7, "claude", null, null, null), .. ends])
            ]);
        yield return ("overflow", Running, [
            new(Result, """{"type":"result","user_message_uuid":"start","subtype":"success","is_error":true,"terminal_reason":"prompt_too_long"}""", new TurnEnded(7, "overflow"))
        ]);
        yield return ("API failure", Running, [
            new(Types + "1977", """{"type":"result","user_message_uuid":"start","subtype":"success","is_error":true,"result":"unavailable","api_error_status":529}""", TurnEnded.ProviderFailure(7, "unavailable", Outage.Passing))
        ]);
        foreach (var (status, outage) in new (string, Outage?)[]
            { ("401", Outage.Lasting), ("403", Outage.Lasting), ("null", Outage.Passing), ("503", Outage.Passing), ("400", null) })
            yield return ("API failure " + status, Running, [
                new(Inferred + Types + "1977", $$"""{"type":"result","user_message_uuid":"start","subtype":"success","is_error":true,"terminal_reason":"api_error","result":"no","api_error_status":{{status}}}""",
                    TurnEnded.ProviderFailure(7, "no", outage))
            ]);
        foreach (var field in new[] { "hello", "msg", "assistant" })
        {
            var changed = field == "assistant" ? extended.Replace("\"uuid\"", "\"extra\":1,\"uuid\"") : extended.Replace(field, "changed");
            yield return ("changed " + field, Running, [new(Stream, text, new Text(7, "hello")), Bad(Inferred + Parser + "168", changed)]);
        }
        yield return ("EOF", Running, [
            new(Tool, uses), new(Ask, ask, held),
            new(Query + "1499", null, new ActProposed(B, ActClass.Read, null, "{}"))
                { Check = read => Assert.True(read.EndOfStream && read.State is { SessionId: "s", Pending.Count: 1 }) },
            new(Query + "1499", null) { Check = read => Assert.False(read.EndOfStream) }
        ]);

        yield return ("broken", Turning, [Bad(Docs + "headless", "{?")]);
        yield return ("request", Turning, [Refuse(Query + "982", """{"type":"control_request","request_id":"x","request":{"subtype":"future"}}""", "x")]);
        yield return ("unsupported hook", Running, [Refuse(Query + "1000-1010", """{"type":"control_request","request_id":"q","request":{"subtype":"hook_callback"}}""")]);
        yield return ("repeat ask", Running, [new(Ask, ask, held), Refuse(Query + "1000", ask.Replace("\"q\"", "\"r\""), "r")]);
        yield return ("absent door", Running, [Refuse(Query + "1071-1088", call)]);
        yield return ("missing meta", Running with { Doors = doors }, [Refuse(Inferred + Query + "1083", call.Replace("_meta", "missing"))]);
        yield return ("response", Turning, [Bad(Types + "3290", """{"type":"control_response","response":{"subtype":"future","request_id":"x"}}""")]);
        yield return ("atomic", Turning, [Bad(Parser + "168", """{"type":"assistant","uuid":"t","message":{"model":"m","content":[{"type":"tool_use","name":"Read","id":"a","input":{}},{"type":"text","text":1}]}}""")]);
        yield return ("bad control", Turning, [Refuse(Ask, """{"type":"control_request","request_id":"q","request":{"subtype":"can_use_tool","tool_name":"Write","input":{}}}""")]);
        yield return ("orphan", Turning, [Bad(Done, """{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"a","content":"?"}]}}""")]);
        foreach (var field in new[] { "subtype", "terminal_reason" })
        {
            var wire = field == "subtype" ? finish.Replace("success", "future") : finish.Replace("completed", "future");
            yield return ("unknown " + field, asked, [
                new(Declarations + "11208", wire, new Malformed(wire), new Usage(7, 5, 2), window, TurnEnded.ProviderFailure(7, "future"))
                    { Check = read => Assert.True(read.State is { Turn: null, Pending.Count: 0 }) },
                new(Inferred + Result, wire)
            ]);
        }
        yield return ("bad time", Turning, [Bad(Types + "2049", """{"type":"rate_limit_event","rate_limit_info":{"status":"rejected","resetsAt":9223372036854775807}}""")]);
        yield return ("unknown kind of another session", Turning, [Bad(Inferred + Ts + "sdksystemmessage", """{"type":"future","session_id":"another","detail":{}}""")]);
        yield return ("unknown kind before a turn", Opening, [Bad(Inferred + Ts + "sdksystemmessage", """{"type":"future","session_id":"s"}""")]);
        yield return ("session", Turning, [Broken(Ts + "sdksystemmessage", """{"type":"result","session_id":"another","subtype":"success","is_error":false}""")]);
        yield return ("stamped failure", Turning, [
            new(Types + "1998-2018", """{"type":"result","subtype":"error_during_execution","is_error":true,"user_message_uuids":["start"],"errors":["failed","details"]}""",
                new Ran(7, "claude", null, null, null), TurnEnded.ProviderFailure(7, "failed\ndetails"))
        ]);
        yield return ("optional status", Running, [
            new(Types + "2049", """{"type":"rate_limit_event","rate_limit_info":{"status":"rejected"}}""", new Quota("rejected", Blocks: true), new LimitHit()),
            new(Types + "1977", """{"type":"result","user_message_uuid":"start","subtype":"error_during_execution","is_error":true,"terminal_reason":"api_error","errors":["unrelated"]}""",
                TurnEnded.ProviderFailure(7, "unrelated", Outage.Passing))
        ]);
        yield return ("replayed tool output", Running, [
            new(Tool, uses),
            new(Parser + "186-193", results.Replace("\"user\"", "\"assistant\"").Replace("\"message\":{", "\"message\":{\"model\":\"m\","),
                new ActProposed(B, ActClass.Read, null, "{}"), new ActDone(B, "found"), write, new ActDone(A, "written")),
            new(Inferred + Done, """{"type":"user","uuid":"again","message":{"content":[{"type":"tool_result","tool_use_id":"a","content":"written"}]}}""")
        ]);
        yield return ("synthetic error", Turning, [
            new(Inferred + Ts + "sdkassistantmessage", """{"type":"assistant","error":"rate_limit","message":{"model":"<synthetic>","content":[{"type":"text","text":"limited"}]}}""",
                new LimitHit()),
            new(Inferred + Types + "1977", """{"type":"result","user_message_uuid":"start","subtype":"success","is_error":true,"api_error_status":429,"result":"limited"}""", new Ran(7, "claude", null, null, null), new TurnEnded(7, "limited"))
        ]);
        yield return ("stamped error", Turning, [
            new(Declarations + "4161",
                """{"type":"assistant","user_message_uuids":["start"],"error":"rate_limit","message":{"model":"<synthetic>","content":[]}}""",
                new Ran(7, "claude", null, null, null), new LimitHit())
        ]);
        var childAsk = ask.Replace("\"tool_name\"", "\"agent_id\":\"child\",\"tool_name\"");
        yield return ("child ask on root", Running, [new(Tool, uses), Refuse(Types + "267-275", childAsk)]);
        yield return ("root observation after child ask", Running, [new(Types + "3202", childAsk, held), Bad(Tool, uses)]);
    }

    public static IEnumerable<object[]> Names() => Cases().Select(row => new object[] { row.Name });

    [Theory, MemberData(nameof(Names))]
    public void Reads_each_line_in_order(string name)
    {
        var (_, state, lines) = Cases().Single(row => row.Name == name);
        foreach (var line in lines)
        {
            var read = Codec.Read(state, line.Wire);
            // Told holds what a call says of itself. These rows hold the order and the raw input.
            static bool Matches(Report? expected, Report? actual) => (expected, actual) switch
            {
                (ActProposed a, ActProposed b) => (a.Files ?? []).Select(f => f.Path).SequenceEqual((b.Files ?? []).Select(f => f.Path))
                    && a == b with { Files = a.Files, About = null },
                _ => expected == actual,
            };
            Assert.True(line.Expected.SequenceEqual(read.Reports, EqualityComparer<Report>.Create(Matches)),
                $"{line.Source} gave [{string.Join<Report>(", ", read.Reports)}], expected [{string.Join<Report>(", ", line.Expected)}]");
            line.Check?.Invoke(read);
            if (read.Reports is [Malformed] && read.Request == null) Assert.Equal(state, read.State);
            state = read.State;
        }
    }
}
