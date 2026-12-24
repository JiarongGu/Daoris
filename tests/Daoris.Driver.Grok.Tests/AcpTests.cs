using System.Text.Json;
using Daoris.Driver.Acp;
using Daoris.Runtime.Protocol;
using Daoris.Runtime;
using Xunit;
using static Daoris.Driver.Grok.Tests.Wire;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Grok.Tests;

public sealed class AcpTests
{
    // AcpDoors offers its stdio child this way; the codec passes whatever it offers.
    static readonly object[] Offered = [new { name = "daoris", command = "dotnet", args = new[] { "doors.dll", "pipe" }, env = Array.Empty<object>() }];

    static AcpSession Codec(RunStart? start = null) => new(start ?? Wire.Start, new GrokDialect(), "tree", []);

    // initialize, session/new and the effort the cast asks for, as the 2026-12-19 runs did.
    static AcpSession Ready(RunStart? start = null)
    {
        var acp = Codec(start);
        acp.Open();
        acp.Read(Initialized);
        acp.Read(Created());
        var ready = acp.Read(Configured(3));
        Assert.IsType<Report.Ready>(Assert.Single(ready.Publish));
        return acp;
    }

    [Fact]
    public void The_opening_offers_no_client_files_or_terminal_and_the_doors_server_with_the_session()
    {
        var acp = new AcpSession(Wire.Start, new GrokDialect(), "tree", Offered);
        var init = Sent(acp.Open(), "initialize").GetProperty("params");
        Assert.Equal(1, init.GetProperty("protocolVersion").GetInt32());
        var client = init.GetProperty("clientCapabilities");
        Assert.False(client.GetProperty("fs").GetProperty("readTextFile").GetBoolean());
        Assert.False(client.GetProperty("fs").GetProperty("writeTextFile").GetBoolean());
        Assert.False(client.GetProperty("terminal").GetBoolean());

        Assert.Empty(acp.Read(Setup).Send);
        var created = Sent(acp.Read(Initialized), "session/new").GetProperty("params");
        Assert.Equal("/work", created.GetProperty("cwd").GetString());
        Assert.Equal("daoris", Assert.Single(created.GetProperty("mcpServers").EnumerateArray()).GetProperty("name").GetString());
        acp.Read(Created());
        Assert.Empty(acp.Read(Configured(3)).Publish);
        var available = acp.Read("""{"method":"_x.ai/mcp/server_status","params":{"name":"daoris","status":"ready"}}""");
        Assert.IsType<Report.Ready>(Assert.Single(available.Publish));
        Assert.Empty(acp.Read("""{"method":"_x.ai/mcp/server_status","params":{"name":"daoris","status":"ready"}}""").Publish);
    }

    [Fact]
    public void Only_the_asked_effort_is_set_when_grok_already_runs_the_model_and_ready_waits_for_its_confirmation()
    {
        var acp = Codec();
        acp.Open();
        acp.Read(Initialized);
        Assert.Empty(acp.Read(Wire.Commands).Publish);
        var set = acp.Read(Created());
        Assert.Empty(set.Publish);
        var effort = Sent(set, "session/set_config_option").GetProperty("params");
        Assert.Equal((SessionId, "reasoning_effort", "low"),
            (effort.GetProperty("sessionId").GetString(), effort.GetProperty("configId").GetString(), effort.GetProperty("value").GetString()));
        var ready = acp.Read(Configured(3));
        Assert.Empty(ready.Send);
        Assert.Equal(new Report.Ready(null, "tree") { Expects = new("grok-4.7", "low") }, Assert.Single(ready.Publish));
    }

    [Fact]
    public void Another_model_is_set_before_the_effort_and_each_reply_must_show_it()
    {
        var acp = Codec(Wire.Start with { Cast = new("grok", "grok-4.6", null) });
        acp.Open();
        acp.Read(Initialized);
        var model = Sent(acp.Read(Created()), "session/set_config_option").GetProperty("params");
        Assert.Equal(("model", "grok-4.6"), (model.GetProperty("configId").GetString(), model.GetProperty("value").GetString()));
        // No effort asked: the one Grok reports is the one that runs.
        var ready = acp.Read(Configured(3, "grok-4.6", "high"));
        Assert.IsType<Report.Ready>(Assert.Single(ready.Publish));
        var turn = acp.Turn(1, new(1, Entry.Brief, "go"));
        var ran = Assert.Single(acp.Read(Stopped(4, model: "grok-4.6")).Publish.OfType<Ran>());
        Assert.Equal(("grok-4.6", "high"), (ran.Model, ran.Effort));
        Assert.Single(turn.Send);
    }

    [Theory]
    [InlineData("grok-4.7", "high")]
    [InlineData("grok-4.5", "high")]
    public void A_setting_grok_did_not_take_ends_the_opening(string model, string effort)
    {
        var acp = Codec(Wire.Start with { Cast = new("grok", "grok-4.5", "low") });
        acp.Open();
        acp.Read(Initialized);
        acp.Read(Created());
        var next = acp.Read(Configured(3, model, effort));
        if (model == "grok-4.5")
        {
            Sent(next, "session/set_config_option");
            next = acp.Read(Configured(4, "grok-4.5", "high"));
        }
        Assert.Contains("grok", next.Lost);
        Assert.Empty(next.Publish);
    }

    [Theory]
    [InlineData("grok-9", null)]
    [InlineData("grok-4.7", "max")]
    public void A_model_or_effort_grok_does_not_offer_is_never_sent(string model, string? effort)
    {
        var acp = Codec(Wire.Start with { Cast = new("grok", model, effort) });
        acp.Open();
        acp.Read(Initialized);
        var refused = acp.Read(Created());
        Assert.Empty(refused.Send);
        Assert.Contains(effort ?? model, refused.Lost);
    }

    [Fact]
    public void A_refused_opening_request_is_lost_with_grok_s_reason()
    {
        var acp = Codec();
        acp.Open();
        acp.Read(Initialized);
        var lost = acp.Read("""{"jsonrpc":"2.0","id":2,"error":{"code":-32000,"message":"Authentication required"}}""");
        Assert.Contains("Authentication required", lost.Lost);
    }

    [Fact]
    public void The_seed_leads_the_first_prompt_only()
    {
        var acp = Ready();
        var first = Sent(acp.Turn(1, new(1, Entry.Brief, "go")), "session/prompt").GetProperty("params");
        Assert.Equal(SessionId, first.GetProperty("sessionId").GetString());
        var part = Assert.Single(first.GetProperty("prompt").EnumerateArray());
        Assert.Equal(("text", "seed\n\ngo"), (part.GetProperty("type").GetString(), part.GetProperty("text").GetString()));
        acp.Read(Stopped(4));
        var second = Sent(acp.Turn(2, new(2, Entry.Brief, "again")), "session/prompt").GetProperty("params");
        Assert.Equal("again", second.GetProperty("prompt")[0].GetProperty("text").GetString());
    }

    [Fact]
    public void A_turn_reports_what_ran_its_words_and_thought_and_ends_with_grok_s_totals()
    {
        var acp = Ready();
        acp.Turn(7, new(1, Entry.Brief, "go"));
        Assert.Empty(acp.Read(Wire.Commands).Publish);
        var thinking = acp.Read(Thought("I need to list every")).Publish.Concat(acp.Read(Thought(" instruction file")).Publish);
        Assert.Equal<Report>([new Ran(7, "grok", null, "grok-4.7", "low")], thinking);
        var words = acp.Read(Said("None")).Publish.Concat(acp.Read(Said(" loaded.")).Publish);
        Assert.Equal<Report>([new Thought(7, "I need to list every instruction file"), new Partial(7, "None"), new Partial(7, " loaded.")], words);
        var end = acp.Read(Stopped(4)).Publish;
        Assert.Equal<Report>([new Text(7, "None loaded."), new Usage(7, 16658 - 1536, 1724), new Fill(7, 18389, 256000, "grok-4.7"),
            new TurnEnded(7, "yielded")], end);
    }

    [Fact]
    public void The_model_grok_names_in_its_result_is_the_better_evidence()
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        acp.Read(Said("hi"));
        var end = acp.Read(Stopped(4, model: "grok-4.6")).Publish;
        // The effort was set for the model that did not answer.
        Assert.Equal(new Ran(1, "grok", null, "grok-4.6", null), end[1]);
        Assert.Contains(new Fill(1, 18389, 256000, "grok-4.6"), end);
    }

    static long Asked(Step step)
    {
        var request = Sent(step, "_x.ai/session/info");
        Assert.Equal(SessionId, request.GetProperty("params").GetProperty("sessionId").GetString());
        return request.GetProperty("id").GetInt64();
    }

    static Fill Told(Step step, Fill expected)
    {
        var fill = Assert.IsType<Fill>(Assert.Single(step.Publish));
        Assert.Equal(expected, fill with { Categories = null });
        return fill;
    }

    [Fact]
    public void Each_answer_of_the_model_brings_what_fills_the_session_counted_once()
    {
        var acp = Ready();
        acp.Turn(7, new(1, Entry.Brief, "go"));
        acp.Read(Said("Fine."));
        Assert.Empty(acp.Read(Answered("a-helper-of-it")).Send);
        var first = acp.Read(Answered());
        Assert.Empty(first.Publish);
        var fill = Told(acp.Read(Filling(Asked(first), 12_000)), new(7, 12_000, 500_000, "grok-4.7"));
        // Its rows for workflows and servers are inside the messages already.
        Assert.Equal<ContextCategory>([new("System prompt", 1390), new("Tool definitions", 9154), new("Messages", 725)], fill.Categories!.Value);
        Told(acp.Read(Filling(Asked(acp.Read(Answered())))), new(7, 18389, 500_000, "grok-4.7"));
        Assert.Equal<Report>([new Text(7, "Fine."), new Usage(7, 16658 - 1536, 1724), new TurnEnded(7, "yielded")], acp.Read(Stopped(4)).Publish);
    }

    [Fact]
    public void An_answer_that_comes_after_its_turn_still_tells_the_parts_and_never_those_of_the_next()
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        acp.Read(Said("Fine."));
        acp.Read(Filling(Asked(acp.Read(Answered())), 12_000));
        var late = Asked(acp.Read(Answered()));
        Assert.Equal(new Fill(1, 18389, 500_000, "grok-4.7"), Assert.Single(acp.Read(Stopped(4)).Publish.OfType<Fill>()));
        Assert.Equal(3, Told(acp.Read(Filling(late)), new(1, 18389, 500_000, "grok-4.7")).Categories!.Value.Length);

        acp.Turn(2, new(2, Entry.Brief, "again"));
        late = Asked(acp.Read(Answered()));
        acp.Read(Stopped(7));
        acp.Turn(3, new(3, Entry.Brief, "and again"));
        Assert.Empty(acp.Read(Filling(late)).Publish);
    }

    [Fact]
    public void A_model_changed_in_a_turn_takes_neither_the_parts_nor_the_window_of_the_one_before()
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        acp.Read(Said("Fine."));
        acp.Read(Filling(Asked(acp.Read(Answered()))));
        acp.Read(Update(new { sessionUpdate = "config_option_update", configOptions = JsonElement.Parse(Options("grok-4.6", "low")) }));
        Assert.Equal<Report>([new Ran(1, "grok", null, "grok-4.6", "low"), new Partial(1, " Go on.")], acp.Read(Said(" Go on.")).Publish);
        Assert.Equal(new Fill(1, 18389, 256_000, "grok-4.6"), Assert.Single(acp.Read(Stopped(4, model: "grok-4.6")).Publish.OfType<Fill>()));
    }

    [Fact]
    public void A_count_from_before_the_model_ever_answered_measures_nothing()
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        acp.Interrupt(1);
        Assert.Equal(new Fill(1, null, 256_000, "grok-4.7"), Assert.Single(acp.Read(Cancelled(4, 1390)).Publish.OfType<Fill>()));
        acp.Turn(2, new(2, Entry.Brief, "again"));
        acp.Read(Stopped(5));
        acp.Turn(3, new(3, Entry.Brief, "more"));
        acp.Interrupt(3);
        Assert.Equal(new Fill(3, 18389, 256_000, "grok-4.7"), Assert.Single(acp.Read(Cancelled(6, 18389)).Publish.OfType<Fill>()));
        // Grok gives zero where it has no count.
        acp.Turn(4, new(4, Entry.Brief, "last"));
        Assert.Equal(new Fill(4, null, 256_000, "grok-4.7"), Assert.Single(acp.Read(Stopped(7).Replace("\"totalTokens\":18389", "\"totalTokens\":0")).Publish.OfType<Fill>()));
    }

    [Theory]
    [InlineData(""" "error":{"code":-32601,"message":"Method not found","data":"unknown ACP extension method: x.ai/session/info"} """)]
    [InlineData(""" "result":{"result":{}} """)]
    public void A_grok_that_cannot_tell_the_parts_still_ends_with_its_total(string answer)
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        acp.Read(Said("Fine."));
        var told = acp.Read($$"""{"jsonrpc":"2.0","id":{{Asked(acp.Read(Answered()))}},{{answer}}}""");
        Assert.Null(told.Lost);
        Assert.Empty(told.Publish);
        Assert.Equal(new Fill(1, 18389, 256_000, "grok-4.7"), Assert.Single(acp.Read(Stopped(4)).Publish.OfType<Fill>()));
    }

    [Fact]
    public void A_native_tool_that_asks_waits_for_a_decision()
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        Assert.Equal<Report>([new Ran(1, "grok", null, "grok-4.7", "low"), new Partial(1, "Running it.")], acp.Read(Said("Running it.")).Publish);
        Assert.Equal<Report>([new Text(1, "Running it.")], acp.Read(ToolCall).Publish);
        Assert.Empty(acp.Read(Pending).Publish);
        var held = acp.Read(Permission);
        Assert.Empty(held.Send);
        var proposal = Assert.Single(held.Publish.OfType<ActProposed>());
        Assert.True(proposal.NeedsDecision);
        var act = new ActId(3, 1, CallId);
        Assert.Equal((act, ActClass.Run, "echo ok > made.txt"), (proposal.Act, proposal.Class, proposal.Input));
        Assert.Equal(new ActAbout(Deed.Run, "echo ok > made.txt") { Tool = "run_terminal_command", Note = "Write ok into made.txt" }, proposal.About);
        var reply = Frame(Assert.Single(acp.Decide(act, true).Send));
        Assert.Equal(0, reply.GetProperty("id").GetInt32());
        Assert.Equal("selected", reply.GetProperty("result").GetProperty("outcome").GetProperty("outcome").GetString());
        Assert.Equal("allow-once", reply.GetProperty("result").GetProperty("outcome").GetProperty("optionId").GetString());
        Assert.Equal<Report>([new ActDone(act, "ok")], acp.Read(Completed("ok")).Publish);
        Assert.Empty(acp.Read(Completed("ok")).Publish);
    }

    [Fact]
    public void A_tool_grok_reports_as_failed_is_a_failed_act_with_its_output()
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        acp.Read(ToolCall);
        var ended = acp.Read(Completed("exit 1").Replace("\"completed\"", "\"failed\"")).Publish;
        Assert.Equal(new ActDone(new(3, 1, CallId), "exit 1") { Failed = true }, ended[^1]);
    }

    // No recorded run edits a file. The diff block is ACP's published shape (protocol v1, Tool Calls).
    [Fact]
    public void An_edit_carries_the_lines_of_its_published_diff_block()
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        acp.Read(Wire.Update(new { sessionUpdate = "tool_call", toolCallId = "e", title = "Edit a.cs", kind = "edit" }));
        var ended = acp.Read(Wire.Update(new { sessionUpdate = "tool_call_update", toolCallId = "e", status = "completed",
            locations = new[] { new { path = "/work/a.cs", line = 4 } },
            content = new object[] { new { type = "diff", path = "/work/a.cs", oldText = "one\ntwo\n", newText = "one\n2\n" },
                new { type = "diff", path = "/work/b.md", oldText = (string?)null, newText = "x\n" } } })).Publish;
        var act = Assert.Single(ended.OfType<ActProposed>());
        Assert.Equal(new ActAbout(Deed.Edit), act.About);
        Assert.Equal([new FileLocation("/work/a.cs", 4) { Patch = " one\n-two\n+2" }, new("/work/b.md") { Patch = "+x" }], act.Files!);
    }

    [Theory]
    [InlineData("search", """{"pattern":"Tail","path":"src"}""", Deed.Search, "Tail", "src")]
    [InlineData("fetch", """{"url":"https://example.org/frost"}""", Deed.Fetch, "https://example.org/frost", null)]
    [InlineData("other", """{"variant":"Note"}""", Deed.Other, "Keep a note", null)]
    public void A_tool_says_what_it_looks_for_or_else_the_title_grok_gave_it(string kind, string input, Deed does, string subject, string? within)
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        acp.Read(Wire.Update(new { sessionUpdate = "tool_call", toolCallId = "t", title = "Keep a note", kind, rawInput = JsonElement.Parse(input) }));
        var ended = acp.Read(Wire.Update(new { sessionUpdate = "tool_call_update", toolCallId = "t", status = "completed" })).Publish;
        Assert.Equal(new ActAbout(does, subject) { Within = within }, Assert.Single(ended.OfType<ActProposed>()).About);
    }

    [Fact]
    public void A_sparse_permission_keeps_the_announced_command_and_its_class()
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        acp.Read(ToolCall);
        var request = Frame(Permission).GetProperty("params").GetProperty("toolCall");
        var sparse = Permission.Replace(request.GetRawText(), JsonSerializer.Serialize(new { toolCallId = CallId }));
        var act = Assert.Single(acp.Read(sparse).Publish.OfType<ActProposed>());
        Assert.Equal((ActClass.Run, "echo ok > made.txt"), (act.Class, act.Input));
    }

    [Fact]
    public void A_permission_asked_before_its_tool_is_seen_proposes_the_act_from_the_request()
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        var asked = acp.Read(Permission);
        var proposed = Assert.Single(asked.Publish.OfType<ActProposed>());
        Assert.Equal((ActClass.Run, "echo ok > made.txt"), (proposed.Class, proposed.Input));
        Assert.Empty(acp.Read(ToolCall).Publish);
        var refusal = Frame(Assert.Single(acp.Decide(proposed.Act, false).Send));
        Assert.Equal("reject-once", refusal.GetProperty("result").GetProperty("outcome").GetProperty("optionId").GetString());
        Assert.Empty(acp.Read(Rejected).Publish);
        Assert.Empty(acp.Decide(proposed.Act, true).Send);
    }

    [Fact]
    public void Without_a_one_time_grant_grok_is_refused_rather_than_given_more()
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        var always = Permission.Replace("""{"optionId":"allow-once","name":"Yes, proceed","kind":"allow_once"},""", "");
        var reply = Frame(Assert.Single(acp.Read(always).Send));
        Assert.Equal("reject-once", reply.GetProperty("result").GetProperty("outcome").GetProperty("optionId").GetString());
    }

    [Fact]
    public void Cancelling_a_prompt_answers_pending_and_late_permission_requests()
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        var proposed = Assert.Single(acp.Read(Permission).Publish.OfType<ActProposed>());
        var cancel = acp.Interrupt(1);
        Assert.Equal(2, cancel.Send.Length);
        static string Outcome(string line) => Frame(line).GetProperty("result").GetProperty("outcome").GetProperty("outcome").GetString()!;
        Assert.Equal("cancelled", Outcome(cancel.Send[1]));
        Assert.Empty(acp.Decide(proposed.Act, true).Send);
        Assert.Equal("cancelled", Outcome(Assert.Single(acp.Read(DoorPermission).Send)));
    }

    [Fact]
    public void Grok_cancelling_a_turn_itself_is_a_failure_and_only_our_cancel_is_an_interrupt()
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        var proposed = Assert.Single(acp.Read(Permission).Publish.OfType<ActProposed>());
        acp.Decide(proposed.Act, false);
        acp.Read(Rejected);
        Assert.Equal(TurnEnded.ProviderFailure(1, "cancelled"), acp.Read(Stopped(4, "cancelled")).Publish[^1]);

        acp.Turn(2, new(2, Entry.Brief, "go"));
        Assert.Empty(acp.Interrupt(1).Send);
        var cancel = Sent(acp.Interrupt(2), "session/cancel");
        Assert.False(cancel.TryGetProperty("id", out _));
        Assert.Equal(SessionId, cancel.GetProperty("params").GetProperty("sessionId").GetString());
        Assert.Empty(acp.Interrupt(null).Send);
        Assert.Equal(new TurnEnded(2, "interrupted"), acp.Read(Stopped(5, "cancelled")).Publish[^1]);
        Assert.Empty(acp.Interrupt(null).Send);
    }

    [Theory]
    [InlineData("max_tokens")]
    [InlineData("refusal")]
    public void Other_stop_reasons_are_grok_s_failures(string reason)
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        Assert.Equal(TurnEnded.ProviderFailure(1, reason), acp.Read(Stopped(4, reason)).Publish[^1]);
    }

    [Fact]
    public void A_broken_final_reply_cannot_leave_a_prompt_waiting_forever()
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        Assert.NotNull(acp.Read("""{"id":4,"result":{}}""").Lost);
    }

    [Fact]
    public void A_failed_prompt_ends_its_turn_with_grok_s_message()
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        var end = acp.Read("""{"jsonrpc":"2.0","id":4,"error":{"code":-32603,"message":"transport failed"}}""");
        Assert.Null(end.Lost);
        Assert.Equal<Report>([TurnEnded.ProviderFailure(1, "transport failed")], end.Publish);

        acp.Turn(2, new(2, Entry.Brief, "retry"));
        var limited = acp.Read("""{"jsonrpc":"2.0","id":5,"error":{"code":-32603,"message":"rate limited"}}""");
        Assert.Equal<Report>([new LimitHit(), new TurnEnded(2, "limited")], limited.Publish);

        acp.Turn(3, new(3, Entry.Brief, "again"));
        var signedOut = acp.Read("""{"jsonrpc":"2.0","id":6,"error":{"code":-32000,"message":"Authentication required"}}""");
        Assert.Null(signedOut.Lost);
        Assert.Equal<Report>([TurnEnded.ProviderFailure(3, "Authentication required", Outage.Lasting)], signedOut.Publish);
    }

    [Fact]
    public void A_tool_with_the_same_prefix_and_no_matching_door_still_needs_a_decision()
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        acp.Read(DoorCall);
        var held = acp.Read(DoorPermission);
        Assert.Empty(held.Send);
        Assert.True(Assert.Single(held.Publish.OfType<ActProposed>()).NeedsDecision);
    }

    [Fact]
    public void The_doors_own_tool_is_granted_once_and_reported_by_the_doors_alone()
    {
        var acp = Ready(Start with { Doors = Start.Doors.Add("hand_back", new("hand_back", "Return", "result")) });
        var act = new ActId(3, 1, "door:1");
        Assert.False(acp.Running(act));
        acp.Turn(1, new(1, Entry.Brief, "go"));
        Assert.Empty(acp.Read(DoorCall).Publish);
        var granted = acp.Read(DoorPermission);
        Assert.Empty(granted.Publish);
        Assert.Equal("allow-once", Frame(Assert.Single(granted.Send)).GetProperty("result").GetProperty("outcome").GetProperty("optionId").GetString());
        Assert.True(acp.Running(act));
        Assert.False(acp.Running(act with { Turn = 2 }));
        Assert.Equal<Report>([new Ran(1, "grok", null, "grok-4.7", "low"), new ActProposed(act, ActClass.Door, "hand_back", "done")],
            acp.Door(new(act, ActClass.Door, "hand_back", "done")).Publish, new ReportEquality());
        Assert.Empty(acp.Read(OtherServer).Publish);
        var observation = acp.Read(Completed("ok").Replace(CallId, "call-other-0")).Publish;
        var seen = Assert.Single(observation.OfType<ActProposed>());
        Assert.Equal(ActClass.Other, seen.Class);
        Assert.False(seen.NeedsDecision);
        Assert.Equal(seen.Act, Assert.Single(observation.OfType<ActDone>()).Act);
        Assert.Empty(acp.Read(DoorCall.Replace("tool_call\"", "tool_call_update\"").Replace("\"title\"", "\"status\":\"completed\",\"title\"")).Publish);
    }

    [Fact]
    public void A_door_with_dots_is_recognized_under_the_name_it_was_listed_with()
    {
        var acp = Ready(Start with { Doors = Start.Doors.Add("own.hand_back", new("hand_back", "Return", "result")) });
        acp.Turn(1, new(1, Entry.Brief, "go"));
        var granted = acp.Read(DoorPermission.Replace("daoris__hand_back", "daoris__own_hand_back"));
        Assert.Empty(granted.Publish);
        Assert.Single(granted.Send);
    }

    [Fact]
    public void Requests_the_client_never_offered_are_answered_as_unknown()
    {
        var acp = Ready();
        var reply = Frame(Assert.Single(acp.Read(Fill("""{"jsonrpc":"2.0","id":"r","method":"fs/read_text_file","params":{"sessionId":"@SESSION@","path":"/work/a"}}""", ("@SESSION@", SessionId))).Send));
        Assert.Equal(("r", -32601), (reply.GetProperty("id").GetString(), reply.GetProperty("error").GetProperty("code").GetInt32()));
    }

    [Fact]
    public void A_broken_line_in_a_turn_is_malformed_and_another_session_s_update_is_not_this_turn_s()
    {
        var acp = Ready();
        acp.Turn(1, new(1, Entry.Brief, "go"));
        Assert.Equal<Report>([new Malformed("{?")], acp.Read("{?").Publish);
        var reload = acp.Read("""{"jsonrpc":"2.0","id":"skills-reload","result":{"result":{"reloaded":1}}}""");
        Assert.Empty(reload.Publish);
        Assert.Null(reload.Lost);
        Assert.Empty(acp.Read(Update(new { sessionUpdate = "agent_message_chunk", content = new { type = "text", text = "x" } }, "other")).Publish);
        var bad = Update(new { sessionUpdate = "agent_message_chunk", content = new { type = "text", text = 5 } });
        Assert.Equal<Report>([new Malformed(bad)], acp.Read(bad).Publish);
        Assert.Equal(new TurnEnded(1, "yielded"), acp.Read(Stopped(4)).Publish[^1]);
    }

    /// <summary>Records with a list compare it by reference; compare them by value.</summary>
    sealed class ReportEquality : IEqualityComparer<Report>
    {
        public bool Equals(Report? x, Report? y) => JsonSerializer.Serialize<object?>(x) == JsonSerializer.Serialize<object?>(y)
            && x?.GetType() == y?.GetType();
        public int GetHashCode(Report report) => 0;
    }
}
