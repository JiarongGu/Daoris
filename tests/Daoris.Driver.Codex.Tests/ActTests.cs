using System.Text.Json;
using Daoris.Runtime;
using Daoris.Runtime.Tests;
using Xunit;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Codex.Tests;

public sealed class ActTests : Rows
{
    [Fact]
    public void A_dynamic_call_received_without_arguments_proposes_the_checked_empty_object()
    {
        var launch = Launch.For(Start with { Doors = Start.Doors.Add("status", DriverContract.Status()) }, Launching.Environment);
        // The recorded server schema requires arguments. Exercise the codec's raw input when a sender omits them.
        var raw = JsonSerializer.Serialize(new { method = "item/tool/call", id = 1, @params = new { threadId, turnId, callId = "call", tool = "status" } });
        var call = Codec.Read(Begin(Open(launch: launch).State).State, raw);
        Assert.Equal("{}", Assert.IsType<ActProposed>(Assert.Single(call.Reports)).Input);
    }

    [Fact]
    public void The_dynamic_schema_describes_and_checks_calls_before_proposing_them()
    {
        var launch = Launch.For(Start with { Doors = Start.Doors.Clear().Add("split", DriverContract.Split()) }, Launching.Environment);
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
        Assert.Matches("^[a-zA-Z0-9_-]{1,64}$", name);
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
    public void Wire_safe_door_names_stay_callable_as_written_even_when_an_alias_would_collide()
    {
        var doors = Start.Doors.Add("daoris_0", new("another", "Another", "input"));
        var launch = Launch.For(Start with { Doors = doors }, Launching.Environment);
        var names = Request(Checked(launch: launch), "ThreadStartParams").GetProperty("dynamicTools")
            .EnumerateArray().ToDictionary(t => t.GetProperty("name").GetString()!, t => t.GetProperty("description").GetString());
        Assert.Equal("Send", names["hand_back"]);
        Assert.Equal("Another", names["daoris_0"]);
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
        var launch = Launch.For(Start with { ReadOnly = true }, Launching.Environment);
        var ready = Reply(Thread(Checked(launch: launch), policy: "never"), new { data = Array.Empty<object>() });
        var command = Item(Begin(ready.State).State, Command("inProgress"), true);
        var request = Ask(command.State, escalation: true);
        Assert.Contains(request.Reports, r => r is RunEnded);
        Assert.Empty(request.Lines);
        Assert.Empty(End(request.State).Reports);
    }

    static ActProposed Accepted(Reading read, object id, ActClass expected, string type = "CommandExecutionRequestApprovalResponse")
    {
        var act = Assert.IsType<ActProposed>(Assert.Single(read.Reports));
        Assert.Equal(expected, act.Class);
        var expectedLine = JsonSerializer.SerializeToElement(new { id, result = new { decision = "accept" } });
        Assert.True(JsonElement.DeepEquals(expectedLine, Answer(read, type)));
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
        Assert.Null(Assert.IsType<Ready>(Assert.Single(ready.Reports)).WindowsSandbox);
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
