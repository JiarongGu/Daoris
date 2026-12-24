using System.Text.Json;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Runtime.Tests;
using Xunit;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Codex.Tests;

public sealed class ActTests : Rows
{
    [Fact]
    public void A_dynamic_call_received_without_arguments_proposes_the_checked_empty_object()
    {
        var launch = Launch.For(Start with { Doors = Start.Doors.Add("status", DriverContract.Status()) }, Required);
        // The recorded server schema requires arguments. Exercise the codec's raw input when a sender omits them.
        var raw = JsonSerializer.Serialize(new { method = "item/tool/call", id = 1, @params = new { threadId, turnId, callId = "call", tool = "status" } });
        var call = Codec.Read(Begin(Open(launch: launch).State).State, raw);
        Assert.Equal("{}", Assert.IsType<ActProposed>(Assert.Single(call.Reports)).Input);
    }

    [Fact]
    public void The_dynamic_schema_describes_and_checks_calls_before_proposing_them()
    {
        var launch = Launch.For(Start with { Doors = Start.Doors.Clear().Add("split", DriverContract.Split()) }, Required);
        var tools = Request(Checked(launch: launch), "ThreadStartParams").GetProperty("dynamicTools");
        DriverContract.CheckSplit(Assert.Single(tools.EnumerateArray()));
        string Call(int id, object parts) => Event("DynamicToolCallParams",
            new { threadId, turnId, callId = $"call{id}", tool = "split", arguments = new { brief = "build", parts } }, id);
        var bad = Codec.Read(Begin(Open(launch: launch).State).State, Call(1, new[] { "one" }));
        Assert.Empty(bad.Reports);
        var result = Answer(bad, "DynamicToolCallResponse").GetProperty("result");
        Assert.False(result.GetProperty("success").GetBoolean());
        Assert.Contains("parts", result.GetProperty("contentItems")[0].GetProperty("text").GetString());
        var valid = Call(2, new[] { 1, 2 });
        var act = Assert.IsType<ActProposed>(Assert.Single(Codec.Read(bad.State, valid).Reports));
        Assert.Equal(JsonElement.Parse(valid).GetProperty("params").GetProperty("arguments").GetRawText(), act.Input);
    }

    [Theory]
    [InlineData(ActEnd.Done)]
    [InlineData(ActEnd.Refused)]
    public void Dynamic_tools_round_trip_door_names_and_wait_for_result(ActEnd outcome)
    {
        var tools = Request(Checked(), "ThreadStartParams").GetProperty("dynamicTools").EnumerateArray().ToArray();
        Assert.Equal(Start.Doors.Count, tools.Length);
        Assert.Distinct(tools.Select(t => t.GetProperty("name").GetString()));
        var tool = tools.Single(t => t.GetProperty("description").GetString() == "Finish");
        Assert.Equal("function", tool.GetProperty("type").GetString());
        Assert.True(JsonElement.DeepEquals(Start.Doors["hand.back"].InputSchema, tool.GetProperty("inputSchema")));
        var name = tool.GetProperty("name").GetString()!;
        Assert.Equal("hand_back_2", name);
        var request = Event("DynamicToolCallParams", new { threadId, turnId, callId = "call", tool = name, arguments = new { result = "done" } }, 42);
        var call = Codec.Read(Begin().State, request);
        var act = Assert.IsType<ActProposed>(Assert.Single(call.Reports));
        Assert.Equal((ActClass.Door, "hand.back", "done", 4, 7), (act.Class, act.Door, act.Input, act.Act.Run, act.Act.Turn));
        Assert.Empty(call.Lines);
        var repeated = Codec.Read(call.State, request);
        Assert.Empty(repeated.Lines);
        Assert.Empty(repeated.Reports);
        var answered = Codec.Result(repeated.State, act.Act, outcome, "answer");
        var reply = Answer(answered, "DynamicToolCallResponse");
        Assert.Equal(42, reply.GetProperty("id").GetInt32());
        var result = reply.GetProperty("result");
        Assert.Equal(outcome == ActEnd.Done, result.GetProperty("success").GetBoolean());
        var content = Assert.Single(result.GetProperty("contentItems").EnumerateArray());
        Assert.Equal(("inputText", "answer"), (content.GetProperty("type").GetString(), content.GetProperty("text").GetString()));
        var resolved = Codec.Read(call.State, Event("ServerRequestResolvedNotification", new { threadId, requestId = 42 }));
        Assert.Empty(Codec.Result(resolved.State, act.Act, outcome, "late").Lines);
    }

    [Fact]
    public void Native_questions_and_unknown_calls_receive_an_error_without_a_proposal()
    {
        var state = Begin().State;
        foreach (var raw in new[] {
            Event("ToolRequestUserInputParams", new { threadId, turnId, itemId = "q", isBlocking = true, questions = Array.Empty<object>() }, "q"),
            Event("DynamicToolCallParams", new { threadId, turnId, tool = "absent", callId = "call", arguments = new { } }, "q") })
        {
            var refused = Codec.Read(state, raw);
            Assert.DoesNotContain(refused.Reports, r => r is ActProposed);
            var line = JsonElement.Parse(Assert.Single(refused.Lines));
            Assert.Equal("q", line.GetProperty("id").GetString());
            Assert.True(line.TryGetProperty("error", out _));
            Assert.Empty(Codec.Read(refused.State, raw).Lines);
        }
    }

    static object Command(string status, string? output = null) => new
    {
        type = "commandExecution", id = "shell", command = "list", commandActions = Array.Empty<object>(), cwd = "/work", status, aggregatedOutput = output
    };
    static Reading Output(Protocol state) => Codec.Read(state,
        Event("CommandExecutionOutputDeltaNotification", new { threadId, turnId, itemId = "shell", delta = "out" }));
    static Reading Ask(Protocol state, bool escalation, string id = "rpc", string approvalId = "callback") =>
        Codec.Read(state, Event("CommandExecutionRequestApprovalParams",
        new { threadId, turnId, itemId = "shell", approvalId, startedAtMs = 1, command = "list",
            additionalPermissions = escalation ? new { network = new { enabled = true } } : null }, id));

    [Fact]
    public void A_reader_approval_ends_the_run_before_a_later_completion_can_pass()
    {
        var launch = Launch.For(Start with { ReadOnly = true }, Required);
        var ready = Reply(Thread(Checked(launch: launch), policy: "never"), new { data = Array.Empty<object>() });
        var command = Item(Begin(ready.State).State, Command("inProgress"), true);
        var request = Ask(command.State, escalation: true);
        Assert.Contains("item/commandExecution/requestApproval", Assert.Single(request.Reports.OfType<RunEnded>()).Reason);
        Assert.Empty(request.Lines);
        Assert.Empty(End(request.State).Reports);
    }

    static ActProposed Accepted(Reading read, object id, ActClass expected, string type = "CommandExecutionRequestApprovalResponse")
    {
        var act = Assert.IsType<ActProposed>(Assert.Single(read.Reports));
        Assert.Equal(expected, act.Class);
        var expectedLine = JsonSerializer.SerializeToElement(new { id, result = new { decision = "accept" } });
        Assert.True(act.NeedsDecision);
        Assert.Empty(read.Lines);
        Assert.True(JsonElement.DeepEquals(expectedLine, Answer(Codec.Decide(read.State, act.Act, true), type)));
        return act;
    }

    [Fact]
    public void A_silent_command_is_proposed_at_completion_and_an_ordinary_disabled_sandbox_ask_is_a_run()
    {
        var command = Item(Begin(Open(null).State).State, Command("inProgress"), true);
        Assert.Empty(command.Reports);
        var done = Item(command.State, Command("completed"));
        var run = Assert.IsType<ActProposed>(done.Reports.First());
        Assert.Equal(ActClass.Run, run.Class);
        Assert.Equal(run.Act, Assert.IsType<ActDone>(done.Reports.Last()).Act);
        var asked = Ask(command.State, false);
        var accepted = Accepted(asked, "rpc", ActClass.Run);
        Assert.Empty(Output(asked.State).Reports);
        Assert.Equal(new ActDone(accepted.Act, "out"), Assert.Single(Item(asked.State, Command("completed", "out")).Reports));
        Accepted(Ask(command.State, true), "rpc", ActClass.Write);
    }

    [Theory]
    [InlineData("linux", "disabled")]
    [InlineData("linux", "unrecognised")]
    [InlineData("macos", "elevated")]
    public void Outside_Windows_the_configured_Windows_level_has_no_effect(string os, string level)
    {
        var ready = Open(level, os: os);
        Assert.Null(Launch.SandboxOf(Assert.IsType<Ready>(Assert.Single(ready.Reports))));
        var command = Item(Begin(ready.State).State, Command("inProgress"), true);
        Accepted(Ask(command.State, false), "rpc", ActClass.Write);
    }

    [Fact]
    public void Each_ordinary_callback_on_one_command_gets_a_seen_act_and_its_own_answer()
    {
        var command = Item(Begin(Open(null).State).State, Command("inProgress"), true);
        var first = Ask(command.State, false);
        var second = Ask(first.State, false, "another", "second");
        var one = Accepted(first, "rpc", ActClass.Run);
        var two = Accepted(second, "another", ActClass.Run);
        Assert.NotEqual(one.Act, two.Act);
        var done = Item(second.State, Command("completed"));
        Assert.Equal([one.Act, two.Act], done.Reports.Select(r => Assert.IsType<ActDone>(r).Act));
    }

    [Fact]
    public void Escalation_after_output_settles_two_distinct_acts_on_the_same_item()
    {
        var command = Item(Begin().State, Command("inProgress"), true);
        var output = Output(command.State);
        var run = Assert.IsType<ActProposed>(Assert.Single(output.Reports));
        Assert.Equal(ActClass.Run, run.Class);
        Assert.Empty(Output(output.State).Reports);
        var asked = Ask(output.State, true);
        var write = Accepted(asked, "rpc", ActClass.Write);
        Assert.NotEqual(run.Act, write.Act);
        var done = Item(asked.State, Command("completed", "out"));
        Assert.Equal([run.Act, write.Act], done.Reports.Select(r => Assert.IsType<ActDone>(r).Act));
    }

    [Fact]
    public void An_ended_turn_request_gets_an_error_and_leaves_the_current_turn_live()
    {
        var next = Begin(End(Begin().State).State, 8, "next");
        var late = Ask(next.State, true);
        var response = JsonElement.Parse(Assert.Single(late.Lines));
        Assert.Equal("rpc", response.GetProperty("id").GetString());
        Assert.True(response.TryGetProperty("error", out _));
        Assert.Empty(late.Reports);
        Assert.Equal(new TurnEnded(8, "yielded"), Assert.Single(End(late.State, id: "next").Reports));
    }

    [Fact]
    public void A_repeated_approval_callback_or_RPC_id_cannot_accept_the_same_command_twice()
    {
        var command = Item(Begin().State, Command("inProgress"), true);
        var accepted = Ask(command.State, true);
        Accepted(accepted, "rpc", ActClass.Write);
        var again = Ask(accepted.State, true, "another");
        Assert.IsType<Malformed>(Assert.Single(again.Reports));
        var reused = Ask(accepted.State, true, approvalId: "other");
        Assert.Empty(reused.Lines);
        Assert.Empty(reused.Reports);
        var ended = End(accepted.State);
        Assert.Empty(Ask(ended.State, true).Lines);
    }

    [Fact]
    public void Approval_refers_to_the_latest_patch_for_that_item()
    {
        var first = Item(Begin().State, new { type = "fileChange", id = "p", status = "inProgress", changes = Array.Empty<object>() }, true);
        var changes = new[] { new { path = "new", kind = new { type = "add" }, diff = "more" } };
        var updated = Codec.Read(first.State, Event("FileChangePatchUpdatedNotification", new { threadId, turnId, itemId = "p", changes }));
        Assert.Empty(updated.Reports);
        var request = Event("FileChangeRequestApprovalParams", new { threadId, turnId, itemId = "p", startedAtMs = 2 }, 6);
        Assert.Equal(JsonSerializer.Serialize(changes), Accepted(Codec.Read(updated.State, request), 6, ActClass.Write, "FileChangeRequestApprovalResponse").Input);
    }

    [Fact]
    public void A_patch_waits_until_its_ask_and_accepts_only_once_without_a_rule()
    {
        object Patch(string status) => new { type = "fileChange", id = "patch", status,
            changes = new[] { new { path = "note", kind = new { type = "add" }, diff = "text" } } };
        var started = Item(Begin().State, Patch("inProgress"), true);
        Assert.Empty(started.Reports);
        var ask = Event("FileChangeRequestApprovalParams", new { threadId, turnId, itemId = "patch", startedAtMs = 2 }, 5);
        var allowed = Codec.Read(started.State, ask);
        var write = Accepted(allowed, 5, ActClass.Write, "FileChangeRequestApprovalResponse");
        Assert.Contains("note", write.Input);
        var completed = Item(allowed.State, Patch("failed"));
        Assert.Equal(write.Act, Assert.IsType<ActDone>(Assert.Single(completed.Reports)).Act);
        var duplicate = Codec.Read(completed.State, ask);
        Assert.Empty(duplicate.Lines);
        Assert.Empty(duplicate.Reports);
    }

    static ActProposed Told(object item) =>
        Assert.IsType<ActProposed>(Item(Begin().State, item).Reports.First());

    static ActProposed Shell(params object[] actions) => Told(new
    {
        type = "commandExecution", id = "shell", command = "pwsh -Command 'inner'", commandActions = actions, cwd = "/work", status = "completed"
    });

    [Fact]
    public void A_command_the_server_recognises_says_what_it_reads_and_is_still_judged_as_a_run()
    {
        var read = Shell(new { type = "read", command = "cat a.cs", name = "a.cs", path = "/work/src/a.cs" });
        Assert.Equal((ActClass.Run, Deed.Read), (read.Class, read.About!.Does));
        Assert.Equal([new FileLocation("/work/src/a.cs")], read.Files);
        Assert.Contains("pwsh", read.Input);

        var search = Shell(new { type = "search", command = "rg Tail src", query = "Tail", path = "src" });
        Assert.Equal(new ActAbout(Deed.Search, "Tail") { Within = "src" }, search.About);
        var list = Shell(new { type = "listFiles", command = "ls src", path = "src" });
        Assert.Equal(new ActAbout(Deed.List) { Within = "src" }, list.About);

        // What the server did not recognise, alone or beside a read, is the command itself without its shell.
        var run = Shell(new { type = "unknown", command = "dotnet test" });
        Assert.Equal(new ActAbout(Deed.Run, "dotnet test"), run.About);
        var mixed = Shell(new { type = "read", command = "cat a.cs", name = "a.cs", path = "/work/a.cs" }, new { type = "unknown", command = "dotnet test" });
        Assert.Equal(new ActAbout(Deed.Run, "cat a.cs; dotnet test"), mixed.About);
        Assert.Null(mixed.Files);
        Assert.Equal(new ActAbout(Deed.Run, "pwsh -Command 'inner'"), Shell([]).About);
    }

    [Theory]
    [InlineData("completed", false)]
    [InlineData("failed", true)]
    [InlineData("declined", true)]
    public void An_item_that_ended_badly_says_so_and_keeps_its_output(string status, bool failed)
    {
        var command = Item(Begin().State, Command("inProgress"), true);
        var done = Assert.IsType<ActDone>(Item(command.State, Command(status, "2 failed")).Reports.Last());
        Assert.Equal((failed, "2 failed"), (done.Failed, done.Result));
        var patch = Item(Begin().State, new { type = "fileChange", id = "p", status,
            changes = new[] { new { path = "/work/a", kind = new { type = "add" }, diff = "text" } } });
        Assert.Equal(failed, Assert.IsType<ActDone>(patch.Reports.Last()).Failed);
    }

    [Fact]
    public void A_patch_names_each_file_and_carries_its_lines()
    {
        const string hunks = "@@ -1,2 +1,2 @@\n one\n-two\n+2\n";
        static object Changed(params object[] changes) => new { type = "fileChange", id = "p", status = "completed", changes };
        var edit = Told(Changed(new { path = "/work/a.cs", kind = new { type = "update" }, diff = hunks }));
        Assert.Equal((Deed.Edit, "/work/a.cs", hunks), (edit.About!.Does, Assert.Single(edit.Files!).Path, edit.Files![0].Patch));
        // The recorded server sends a new file as its whole text (Captures, fileChange add).
        var add = Told(Changed(new { path = "/work/b.md", kind = new { type = "add" }, diff = "x\ny\n" }));
        Assert.Equal((Deed.Write, "+x\n+y"), (add.About!.Does, Assert.Single(add.Files!).Patch));
        var gone = Told(Changed(new { path = "/work/c", kind = new { type = "delete" }, diff = "z" }));
        Assert.Equal((Deed.Delete, "-z"), (gone.About!.Does, Assert.Single(gone.Files!).Patch));
        var moved = Told(Changed(new { path = "/work/d", kind = new { type = "update", move_path = "/work/e" }, diff = hunks }));
        Assert.Equal((Deed.Move, "/work/e"), (moved.About!.Does, Assert.Single(moved.Files!).To));
        var several = Told(Changed(new { path = "/work/a.cs", kind = new { type = "update" }, diff = hunks },
            new { path = "/work/b.md", kind = new { type = "add" }, diff = "x" }));
        Assert.Equal(Deed.Edit, several.About!.Does);
        Assert.Equal(["/work/a.cs", "/work/b.md"], several.Files!.Select(f => f.Path));
    }

    [Fact]
    public void A_web_search_says_what_it_looked_for_once_the_server_knows()
    {
        var started = Item(Begin().State, new { type = "webSearch", id = "w", query = "" }, true);
        var act = Assert.IsType<ActProposed>(Assert.Single(started.Reports));
        Assert.Equal(new ActAbout(Deed.WebSearch), act.About);
        Reading End(object action) => Item(started.State, new { type = "webSearch", id = "w", query = "frost dates", action });
        var searched = Assert.IsType<ActDone>(Assert.Single(End(new { type = "search", query = "frost dates" }).Reports));
        Assert.Equal(new ActAbout(Deed.WebSearch, "frost dates"), searched.About);
        var opened = Assert.IsType<ActDone>(Assert.Single(End(new { type = "openPage", url = "https://example.org/frost" }).Reports));
        Assert.Equal(new ActAbout(Deed.Fetch, "https://example.org/frost"), opened.About);
    }

    [Fact]
    public void A_connected_tool_names_its_server_and_reports_its_words_or_its_error()
    {
        static object Call(object? result, object? error, string status) => new
        {
            type = "mcpToolCall", id = "m", server = "garden", tool = "water", arguments = new { litres = 3, bed = "north" }, status, result, error
        };
        var done = Item(Begin().State, Call(new { content = new object[] { new { type = "text", text = "watered" } } }, null, "completed"));
        Assert.Equal(new ActAbout(Deed.Other, "north") { Tool = "garden/water", Service = true }, Assert.IsType<ActProposed>(done.Reports.First()).About);
        Assert.Equal((false, "watered"), Assert.IsType<ActDone>(done.Reports.Last()) is var good ? (good.Failed, good.Result) : default);
        var failed = Assert.IsType<ActDone>(Item(Begin().State, Call(null, new { message = "no water" }, "failed")).Reports.Last());
        Assert.Equal((true, "no water"), (failed.Failed, failed.Result));
    }

    [Fact]
    public void Other_seen_native_items_match_by_id_even_when_completions_cross()
    {
        var read = new { type = "imageView", id = "r", path = "pic" };
        var fetch = new { type = "webSearch", id = "f", query = "docs" };
        var first = Item(Begin().State, read, true);
        var second = Item(first.State, fetch, true);
        var fetched = Item(second.State, fetch);
        var viewed = Item(fetched.State, read);
        var reports = first.Reports.Concat(second.Reports).Concat(fetched.Reports).Concat(viewed.Reports).ToArray();
        foreach (var act in reports.OfType<ActProposed>()) Assert.Contains(reports.OfType<ActDone>(), done => done.Act == act.Act);
        Assert.Equal([ActClass.Read, ActClass.Fetch], reports.OfType<ActProposed>().Select(a => a.Class).Order());
    }
}
