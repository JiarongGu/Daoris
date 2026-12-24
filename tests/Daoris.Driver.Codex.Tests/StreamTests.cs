using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Xunit;
using static Daoris.Runtime.Report;

namespace Daoris.Driver.Codex.Tests;

public sealed class StreamTests : Rows
{
    [Fact]
    public void Plan_and_patch_belong_to_the_reporting_turn()
    {
        var state = Begin().State;
        var plan = Codec.Read(state, Event("TurnPlanUpdatedNotification", new
        {
            threadId, turnId, plan = new[] { new { step = "check", status = "inProgress" } }
        }));
        var report = Assert.IsType<Progress>(Assert.Single(plan.Reports));
        Assert.Equal(new PlanStep("check", "inProgress"), Assert.Single(report.Steps!));
        var patch = Codec.Read(plan.State, Event("TurnDiffUpdatedNotification", new { threadId, turnId, diff = "+枝" }));
        var change = Assert.IsType<Progress>(Assert.Single(patch.Reports));
        Assert.Equal((report.Turn, "+枝"), (change.Turn, change.Patch));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Settings_belong_to_the_current_or_next_turn_only(bool updated)
    {
        var user = new { type = "userMessage", id = "user", clientId = "client", content = Array.Empty<object>() };
        var first = Item(Begin().State, user);
        if (updated)
        {
            first = Codec.Read(first.State, Tier("live", "low"));
            Assert.Equal(new Ran(7, "codex", null, "live", "low"), Assert.Single(first.Reports));
        }
        var idle = End(first.State).State;
        if (updated) idle = Codec.Read(idle, Tier("next", null)).State;
        var second = Begin(idle, 8, "second");
        var confirmed = Codec.Read(second.State, Event("ItemCompletedNotification", new { threadId, turnId = "second", item = user, completedAtMs = 2 }));
        Assert.Equal(new Ran(8, "codex", null, updated ? "next" : null, null), Assert.Single(confirmed.Reports));
    }

    [Fact]
    public void Only_a_matching_interrupt_rejection_can_end_an_active_run()
    {
        var state = Begin().State;
        Assert.Empty(Codec.Interrupt(state, 6).Lines);
        var stop = Codec.Interrupt(state, 7);
        Request(stop, "TurnInterruptParams");
        Assert.Empty(Codec.Interrupt(stop.State, 7).Lines);
        var id = JsonElement.Parse(Assert.Single(stop.Lines)).GetProperty("id");
        var rejected = JsonSerializer.Serialize(new { id, error = new { code = -1, message = "cannot interrupt" } });
        Assert.Equal(new RunEnded("cannot interrupt"), Assert.Single(Codec.Read(stop.State, rejected).Reports));
        var next = Begin(End(stop.State).State, 8, "another");
        var late = Codec.Read(next.State, rejected);
        Assert.Empty(late.Reports);
        Assert.Equal(new TurnEnded(8, "yielded"), Assert.Single(End(late.State, id: "another").Reports));
    }

    [Fact]
    public void An_invalid_steer_reply_retires_the_request_but_the_turn_still_recognises_its_echo()
    {
        var offer = Codec.Say(Begin().State, 7, new(2, Entry.Message, "more", From: RuntimeProtocol.Person), "extra");
        var id = JsonElement.Parse(offer.Lines.Single()).GetProperty("id");
        var item = new { type = "userMessage", id = "steer", clientId = "extra", content = Array.Empty<object>() };
        void Ignored(Reading bad)
        {
            Assert.Empty(bad.Reports);
            Assert.Empty(Item(bad.State, item).Reports);
            var duplicate = RawReply(offer with { State = bad.State }, new { turnId });
            Assert.DoesNotContain(duplicate.Reports, r => r is SayTaken or SayNotTaken);
        }
        var wrong = RawReply(offer, new { turnId = "other" });
        Ignored(wrong);
        Ignored(Codec.Read(offer.State, JsonSerializer.Serialize(new { id, result = new { turnId }, error = new { code = -1, message = "why" } })));
        foreach (object error in new object[] { new { }, new { code = -1 }, new { code = "bad", message = "why" }, new { code = -1, message = 1 } })
            Ignored(Codec.Read(offer.State, JsonSerializer.Serialize(new { id, error })));
        var next = Begin(End(wrong.State).State, 8, "next");
        var foreign = Codec.Read(next.State, Event("ItemCompletedNotification", new { threadId, turnId = "next", item, completedAtMs = 2 }));
        Assert.IsType<Malformed>(Assert.Single(foreign.Reports));
    }

    static string Reroute(string id = turnId, string model = "replacement") => Event("ModelReroutedNotification",
        new { threadId, turnId = id, fromModel = "actual", toModel = model, reason = "highRiskCyberActivity" });

    [Fact]
    public void An_early_reroute_requires_one_consistent_turn_id()
    {
        var sent = Codec.Turn(Open().State, 7, new(1, Entry.Brief, "go"), "client");
        var missing = Codec.Read(sent.State, """
            {"method":"model/rerouted","params":{"threadId":"thread","fromModel":"actual","toModel":"other","reason":"highRiskCyberActivity"}}
            """);
        Assert.IsType<Malformed>(Assert.Single(missing.Reports));
        Assert.Equal(sent.State, missing.State);

        var first = Codec.Read(sent.State, Reroute("foreign"));
        Assert.Empty(first.Reports);
        var conflict = Codec.Read(first.State, Reroute());
        Assert.Collection(conflict.Reports, r => Assert.IsType<Malformed>(r), r => Assert.IsType<RunEnded>(r));
        Assert.Empty(Reply(sent with { State = conflict.State }, new { turn = WireTurn("inProgress") }).Reports);
    }

    [Fact]
    public void A_reroute_without_a_live_turn_can_precede_the_next_confirmation()
    {
        var idle = Codec.Read(Open().State, Reroute());
        Assert.Empty(idle.Reports);
        var user = Item(Begin(idle.State).State, new { type = "userMessage", id = "user", clientId = "client", content = Array.Empty<object>() });
        // The level was the other model's. This one has not said what it runs at.
        Assert.Equal(new Ran(7, "codex", null, "replacement", null), Assert.Single(user.Reports));
        // Its own word names it again.
        Assert.Equal(new Ran(7, "codex", null, "replacement", "high"), Assert.Single(Codec.Read(user.State, Tier("replacement", "high")).Reports));
    }

    [Theory]
    [InlineData(false, "newer", "low")]
    [InlineData(true, "latest", null)]
    public void Settings_and_reroutes_before_the_start_reply_apply_in_arrival_order(bool reroutedAgain, string expected, string? effort)
    {
        var sent = Codec.Turn(Open().State, 7, new(1, Entry.Brief, "go"), "client");
        var first = Codec.Read(sent.State, Reroute());
        var settings = Codec.Read(first.State, Tier("newer", "low"));
        var foreign = Reply(sent with { State = settings.State }, new { turn = WireTurn("inProgress", id: "other") });
        Assert.IsType<RunEnded>(foreign.Reports.Last());
        var pending = reroutedAgain ? Codec.Read(settings.State, Reroute(model: "latest")) : settings;
        var accepted = Reply(sent with { State = pending.State }, new { turn = WireTurn("inProgress") });
        Assert.Empty(first.Reports.Concat(settings.Reports).Concat(pending.Reports).Concat(accepted.Reports));
        var echo = Item(accepted.State, new { type = "userMessage", id = "user", clientId = "client", content = Array.Empty<object>() });
        Assert.Equal(new Ran(7, "codex", null, expected, effort), Assert.Single(echo.Reports));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_reroute_before_the_user_echo_reopens_with_the_replacement_models_limit(bool beforeReply)
    {
        var sent = Codec.Turn(Open().State, 7, new(1, Entry.Brief, "go"), "client");
        Reading Accept(Protocol state, string id = turnId) => Reply(sent with { State = state }, new { turn = WireTurn("inProgress", id: id) });
        var route = Codec.Read(beforeReply ? sent.State : Accept(sent.State).State, Reroute());
        Assert.Empty(route.Reports);
        if (beforeReply)
        {
            Assert.IsType<RunEnded>(Accept(route.State, "foreign").Reports.Last());
            route = Accept(route.State);
            Assert.Empty(route.Reports);
        }
        var echo = Item(route.State, new { type = "userMessage", id = "user", clientId = "client", content = Array.Empty<object>() });
        var card = new Card("codex") { Models = [new("requested", 500), new("replacement", 200), new("other", 100)], Seeding = Seeding.Plain };
        var given = new Given(null, Harness.Full, ImmutableSortedDictionary<string, Door>.Empty, Start.Env, Start.Cast, Start.Env.Clear(), "", "") { Own = OwnRules.Free };
        var work = Session.Fold(new Session("s"), new SessionFact.RunOpened("s", 1, Start.Cast, null, Opening.Cold, card.Seeding, [], 500, 0));
        foreach (var ran in echo.Reports.OfType<Ran>())
            work = Session.Fold(work, SessionFact.Read(new SessionFact.TurnRan("s", 1, 7, ran).ToMessage()));
        Assert.Equal("replacement", work.Ran?.Model);
        work = Session.Fold(work, new SessionFact.TurnEnded("s", 1, 7, work.Ran, "limited"));
        work = Session.Fold(work, new SessionFact.RunClosed("s", 1, "limited", RunCause.Runtime));
        Assert.Equal(190, Assert.IsType<RunPlan.Seed>(RunPlan.Decide(work, card, given, 10)).Opened.Limit);
    }

    [Fact]
    public void Only_our_user_message_confirms_the_seed_and_rerouting_refines_the_model()
    {
        var sending = Codec.Turn(Open().State, 7, new(1, Entry.Brief, "go"), "client");
        var p = Request(sending, "TurnStartParams");
        Assert.Equal((threadId, "client", "seed\n\ngo"), (p.GetProperty("threadId").GetString(),
            p.GetProperty("clientUserMessageId").GetString(), p.GetProperty("input")[0].GetProperty("text").GetString()));
        Assert.False(p.TryGetProperty("effort", out _));
        var accepted = Begin();
        var started = Codec.Read(accepted.State, Event("TurnStartedNotification", new { threadId, turn = WireTurn("inProgress") }));
        Assert.Empty(sending.Reports.Concat(accepted.Reports).Concat(started.Reports));
        object User(string clientId) => new { type = "userMessage", id = "user", clientId, content = Array.Empty<object>() };
        Assert.IsType<Malformed>(Assert.Single(Item(started.State, User("foreign")).Reports));
        var confirmed = Item(started.State, User("client"), true);
        Assert.Equal(new Ran(7, "codex", null, "actual", "medium"), Assert.Single(confirmed.Reports));
        Assert.Empty(Item(confirmed.State, User("client")).Reports);
        var routed = Codec.Read(confirmed.State, Reroute());
        Assert.Equal(new Ran(7, "codex", null, "replacement", null), Assert.Single(routed.Reports));
        var next = Codec.Turn(End(routed.State).State, 8, new(2, Entry.Message, "again", From: RuntimeProtocol.Person), "next");
        Assert.Equal("again", Request(next, "TurnStartParams").GetProperty("input")[0].GetProperty("text").GetString());
        var late = Codec.Say(next.State, 7, new(3, Entry.Message, "late", From: RuntimeProtocol.Person), "late");
        Assert.Equal(new SayNotTaken(3), Assert.Single(late.Reports));
        Assert.Empty(late.Lines);
    }

    [Fact]
    public void Deltas_text_and_thought_arrive_once_despite_turn_summaries_and_two_compaction_forms()
    {
        var state = Begin().State;
        var partial = Codec.Read(state, Event("AgentMessageDeltaNotification", new { threadId, turnId, itemId = "a", delta = "he" }));
        Assert.Equal(new Partial(7, "he"), Assert.Single(partial.Reports));
        var text = Item(partial.State, new { type = "agentMessage", id = "a", text = "hello" });
        Assert.Equal(new Text(7, "hello"), Assert.Single(text.Reports));
        var thought = Item(text.State, new { type = "reasoning", id = "b", summary = new[] { "one", "two" }, content = Array.Empty<string>() });
        Assert.Equal(new Thought(7, "one\ntwo"), Assert.Single(thought.Reports));
        var compacted = Item(thought.State, new { type = "contextCompaction", id = "c" });
        var old = Codec.Read(compacted.State, Event("ContextCompactedNotification", new { threadId, turnId }));
        Assert.IsType<ProviderCompacted>(Assert.Single(compacted.Reports.Concat(old.Reports)));
        Assert.Equal(new TurnEnded(7, "yielded"), Assert.Single(End(old.State).Reports));
    }

    [Theory]
    [InlineData("completed", null, "yielded")]
    [InlineData("interrupted", null, "interrupted")]
    [InlineData("failed", "contextWindowExceeded", "overflow")]
    [InlineData("failed", "usageLimitExceeded", "limited")]
    [InlineData("failed", "projectSpendLimitExceeded", "limited")]
    [InlineData("failed", "apiKeySpendLimitExceeded", "limited")]
    [InlineData("failed", "organizationSpendLimitExceeded", "limited")]
    [InlineData("failed", "rateLimitExceeded", "providerFailed")]
    [InlineData("failed", "serverOverloaded", "providerFailed")]
    [InlineData("failed", "other", "providerFailed")]
    public void A_retry_ends_nothing_and_only_typed_limits_exhaust_the_account(string status, string? code, string reason)
    {
        var retry = Codec.Read(Begin().State, Event("ErrorNotification", new { threadId, turnId, error = Failure("usageLimitExceeded"), willRetry = true }));
        Assert.Empty(retry.Reports);
        var reports = End(retry.State, status, code is null ? null : Failure(code)).Reports;
        var end = Assert.IsType<TurnEnded>(reports.Last());
        Assert.Equal((7, reason), (end.Turn, end.Reason));
        if (reason == "providerFailed") Assert.Contains(code!, end.Detail);
        if (reason == "limited") Assert.Equal(new LimitHit(), reports.First());
        Assert.Equal(reason == "limited" ? 2 : 1, reports.Length);
    }

    [Theory]
    [InlineData("unauthorized", Outage.Lasting)]
    [InlineData("modelNotFound", Outage.Lasting)]
    [InlineData("serverOverloaded", Outage.Passing)]
    [InlineData("rateLimitExceeded", Outage.Passing)]
    [InlineData("""{"responseStreamDisconnected":{"httpStatusCode":null}}""", Outage.Passing)]
    [InlineData("""{"httpConnectionFailed":{"httpStatusCode":503}}""", Outage.Passing)]
    [InlineData("""{"httpConnectionFailed":{"httpStatusCode":401}}""", Outage.Lasting)]
    [InlineData("""{"httpConnectionFailed":{"httpStatusCode":400}}""", null)]
    [InlineData("cyberPolicy", null)]
    [InlineData("badRequest", null)]
    [InlineData("tooManyDenials", null)]
    [InlineData("other", null)]
    public void Only_an_account_or_service_that_cannot_serve_is_an_outage(string code, Outage? outage)
    {
        object error = code.StartsWith('{') ? JsonElement.Parse(code) : code;
        var end = Assert.IsType<TurnEnded>(End(Begin().State, "failed", Failure(error)).Reports.Last());
        Assert.Equal(("providerFailed", outage), (end.Reason, end.Outage));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_malformed_completion_ends_once_and_keeps_a_definitive_failure(bool limited)
    {
        var raw = JsonSerializer.Serialize(new { method = "turn/completed", @params = new { threadId, turn = WireTurn("unknown") } });
        var state = Begin().State;
        if (limited) state = Codec.Read(state, Event("ErrorNotification",
            new { threadId, turnId, error = Failure("usageLimitExceeded"), willRetry = false })).State;
        var result = Codec.Read(state, raw);
        Assert.Equal(new Malformed(raw), result.Reports.First());
        var end = Assert.IsType<TurnEnded>(result.Reports.Last());
        Assert.Equal((7, limited ? "limited" : "providerFailed"), (end.Turn, end.Reason));
        Assert.Equal(limited, result.Reports.OfType<LimitHit>().Any());
        Assert.Empty(Codec.Read(result.State, raw).Reports);
        Assert.Equal(new TurnEnded(8, "yielded"), Assert.Single(End(Begin(result.State, 8, "next").State, id: "next").Reports));
    }

    [Fact]
    public void An_ambiguous_error_variant_preserves_the_message_and_the_turn_end()
    {
        foreach (object code in new object[] { new { }, new { usageLimitExceeded = true, another = 1 } })
        {
            var turn = WireTurn("failed", Failure(code));
            var raw = JsonSerializer.Serialize(new { method = "turn/completed", @params = new { threadId, turn } });
            var end = Codec.Read(Begin().State, raw);
            Assert.Equal(TurnEnded.ProviderFailure(7, "failed"), Assert.Single(end.Reports));
        }
    }

    [Fact]
    public void A_structured_error_names_its_variant()
    {
        var error = Failure(new { httpConnectionFailed = new { httpStatusCode = 500 } });
        var end = Assert.IsType<TurnEnded>(Assert.Single(End(Begin().State, "failed", error).Reports));
        Assert.Contains("httpConnectionFailed", end.Detail);
    }

    [Fact]
    public void A_start_reply_without_a_turn_id_fails_only_that_turn_and_keeps_the_seed()
    {
        var sent = Codec.Turn(Open().State, 7, new(1, Entry.Message, "go", From: RuntimeProtocol.Person), "client");
        var bad = RawReply(sent, new { turn = new { status = "inProgress" } });
        var end = Assert.Single(bad.Reports.OfType<TurnEnded>());
        Assert.Equal((7, "providerFailed"), (end.Turn, end.Reason));
        var late = Item(bad.State, new { type = "agentMessage", id = "m", text = "late" });
        Assert.Empty(late.Reports);
        Assert.IsType<RunEnded>(End(late.State, id: "unrelated").Reports.Last());
        var retry = Codec.Turn(late.State, 8, new(1, Entry.Message, "go", From: RuntimeProtocol.Person), "retry");
        Assert.Empty(End(retry.State).Reports);
        Assert.Equal("[Conversation history including previous requests and replies]\nseed\n\n[End of history. The current message to answer follows.]\ngo", Request(retry, "TurnStartParams").GetProperty("input")[0].GetProperty("text").GetString());
    }

    [Fact]
    public void A_rejected_first_turn_does_not_spend_the_seed()
    {
        var sent = Codec.Turn(Open().State, 7, new(1, Entry.Message, "go", From: RuntimeProtocol.Person), "client");
        var id = JsonElement.Parse(Assert.Single(sent.Lines)).GetProperty("id");
        var refused = Codec.Read(sent.State, JsonSerializer.Serialize(new { id, error = new { code = -1, message = "busy" } }));
        Assert.Equal(TurnEnded.ProviderFailure(7, "busy"), Assert.Single(refused.Reports));
        Assert.IsType<RunEnded>(End(refused.State).Reports.Last());
        var retry = Codec.Turn(refused.State, 8, new(1, Entry.Message, "go", From: RuntimeProtocol.Person), "retry");
        Assert.Equal("[Conversation history including previous requests and replies]\nseed\n\n[End of history. The current message to answer follows.]\ngo", Request(retry, "TurnStartParams").GetProperty("input")[0].GetProperty("text").GetString());
    }

    [Fact]
    public void A_bad_line_leaves_the_turn_live_but_EOF_ends_routing()
    {
        var starting = Codec.Turn(Open().State, 7, new(1, Entry.Message, "go", From: RuntimeProtocol.Person), "client");
        var metadata = Event("TurnModerationMetadataNotification", new { threadId, turnId, metadata = (object?)null });
        var early = Codec.Read(starting.State, metadata);
        Assert.Empty(early.Reports);
        Assert.Equal(starting.State, early.State);
        var state = Reply(starting with { State = early.State }, new { turn = WireTurn("inProgress") }).State;
        Assert.Empty(Codec.Read(state, metadata).Reports);
        foreach (var raw in new[] { "{?", """{"method":"new","params":{}}""", """{"id":999,"result":{}}""",
            """{"method":"turn/moderationMetadata","params":{"threadId":"thread","turnId":"turn"}}""",
            metadata.Replace("turn/moderationMetadata", "turn/unknown") })
        {
            var bad = Codec.Read(state, raw);
            Assert.Equal(new Malformed(raw), Assert.Single(bad.Reports));
            Assert.Equal(state, bad.State);
        }
        var eof = Codec.Read(state, null);
        Assert.True(eof.EndOfStream);
        Assert.Empty(End(eof.State).Reports);
    }

    [Theory]
    [InlineData("""{"type":"futureKind","id":"f","detail":1}""")]
    public void An_observed_item_of_class_other_leaves_the_turn_live(string item)
    {
        var started = Codec.Read(Begin().State, """{"method":"item/started","params":{"threadId":"thread","turnId":"turn","startedAtMs":1,"item":""" + item + "}}");
        var proposed = Assert.IsType<Report.ActProposed>(Assert.Single(started.Reports));
        Assert.Equal(ActClass.Other, proposed.Class);
        var done = Codec.Read(started.State, """{"method":"item/completed","params":{"threadId":"thread","turnId":"turn","completedAtMs":2,"item":""" + item + "}}");
        Assert.IsType<Report.ActDone>(Assert.Single(done.Reports));
        Assert.Equal(new Report.TurnEnded(7, "yielded"), Assert.Single(End(done.State).Reports));
    }

    [Theory]
    [InlineData(false, "thread")]
    [InlineData(true, "thread")]
    [InlineData(false, "foreign")]
    public void A_message_of_an_unknown_kind_is_recorded_and_changes_nothing(bool accepted, string thread)
    {
        var sent = Codec.Turn(Open().State, 7, new(1, Entry.Message, "go", From: RuntimeProtocol.Person), "client");
        var state = accepted ? Begin().State : sent.State;
        var raw = """{"method":"future/message","params":{"turnId":"turn","detail":{},"threadId":"{thread}"}}""".Replace("{thread}", thread);
        var read = Codec.Read(state, raw);
        Assert.Equal(new Report.Malformed(raw), Assert.Single(read.Reports));
        Assert.Equal(state, read.State);
        Assert.Empty(read.Lines);
        var open = Open().State;
        var idle = Codec.Read(open, raw);
        Assert.Equal(new Report.Malformed(raw), Assert.Single(idle.Reports));
        Assert.Equal(open, idle.State);
    }

    [Theory]
    [InlineData("futureApproval", false)]
    [InlineData("item/future/requestApproval", true)]
    [InlineData("future/call", true)]
    public void An_unknown_method_changes_nothing_in_a_reader_or_with_a_foreign_thread(string method, bool request)
    {
        var launch = Launch.For(Start with { ReadOnly = true }, Required);
        var ready = Reply(Thread(Checked(launch: launch), policy: "never"), new { data = Array.Empty<object>() });
        foreach (var state in new[] { ready.State, Begin(ready.State).State, Begin().State })
        {
            var raw = request
                ? """{"id":"r1","method":"{m}","params":{"threadId":"foreign","turnId":"turn"}}""".Replace("{m}", method)
                : """{"method":"{m}","params":{"threadId":"foreign","turnId":"turn"}}""".Replace("{m}", method);
            var read = Codec.Read(state, raw);
            Assert.Equal(new Report.Malformed(raw), Assert.Single(read.Reports));
            if (!request)
            {
                Assert.Equal(state, read.State);
                Assert.Empty(read.Lines);
                continue;
            }
            // The answer is one error and no result; the dedup test shows the id is reserved.
            using var answer = System.Text.Json.JsonDocument.Parse(Assert.Single(read.Lines));
            Assert.Equal("r1", answer.RootElement.GetProperty("id").GetString());
            Assert.Equal(-32601, answer.RootElement.GetProperty("error").GetProperty("code").GetInt32());
            Assert.False(answer.RootElement.TryGetProperty("result", out _));
        }
    }

    [Fact]
    public void An_unknown_server_request_is_answered_once_and_a_repeated_or_used_id_is_dropped()
    {
        var unknown = """{"id":"r1","method":"future/call","params":{"threadId":"thread"}}""";
        var first = Codec.Read(Begin().State, unknown);
        Assert.Single(first.Lines);
        var again = Codec.Read(first.State, unknown);
        Assert.Empty(again.Lines);
        Assert.Empty(again.Reports);
        // An id a known request already used is not answered again by an unknown one.
        var known = Codec.Read(Begin().State, """{"id":"r2","method":"item/tool/call","params":{"threadId":"thread","turnId":"turn"}}""");
        var clash = Codec.Read(known.State, """{"id":"r2","method":"future/call","params":{"threadId":"thread"}}""");
        Assert.Empty(clash.Lines);
        Assert.Empty(clash.Reports);
    }

    [Fact]
    public void An_approval_request_in_a_read_only_launch_ends_it_even_when_the_codec_does_not_list_it()
    {
        var launch = Launch.For(Start with { ReadOnly = true }, Required);
        var ready = Reply(Thread(Checked(launch: launch), policy: "never"), new { data = Array.Empty<object>() });
        var read = Codec.Read(ready.State, """{"id":"r1","method":"execCommandApproval","params":{"threadId":"thread"}}""");
        Assert.Contains(read.Reports, report => report is Report.RunEnded);
    }

    [Fact]
    public void A_contradictory_item_id_cannot_publish_text_or_settle_another_kind_of_item()
    {
        var started = Item(Begin().State, new { type = "agentMessage", id = "m", text = "" }, true);
        var wrong = Item(started.State, new { type = "reasoning", id = "m", summary = new[] { "bad" } });
        Assert.IsType<Malformed>(Assert.Single(wrong.Reports));
        var message = new { type = "agentMessage", id = "m", text = "right" };
        var completed = Item(wrong.State, message);
        Assert.Equal(new Text(7, "right"), Assert.Single(completed.Reports));
        Assert.IsType<Malformed>(Assert.Single(Item(completed.State, message).Reports));
    }

    [Fact]
    public void The_turn_reply_must_bind_the_id_before_any_effect_can_be_proposed()
    {
        var sent = Codec.Turn(Open().State, 7, new(1, Entry.Message, "go", From: RuntimeProtocol.Person), "client");
        var early = Codec.Read(sent.State, Event("TurnStartedNotification", new { threadId, turn = WireTurn("inProgress") }));
        Assert.Empty(early.Reports);
        var effect = Item(early.State, new { type = "webSearch", id = "f", query = "unexpected" }, true);
        Assert.DoesNotContain(effect.Reports, r => r is ActProposed);
        Assert.IsType<RunEnded>(effect.Reports.Last());
    }

    [Fact]
    public void Foreign_thread_unsolicited_turn_and_replaced_turn_are_fatal()
    {
        var active = Begin().State;
        foreach (var read in new[] {
            Codec.Read(active, Event("AgentMessageDeltaNotification", new { threadId = "other", turnId, itemId = "a", delta = "bad" })),
            Codec.Read(Open().State, Event("TurnStartedNotification", new { threadId, turn = WireTurn("inProgress") })),
            End(active, id: "other") })
        {
            Assert.Collection(read.Reports, x => Assert.IsType<Malformed>(x), x => Assert.IsType<RunEnded>(x));
            Assert.Empty(End(read.State).Reports);
        }
    }
}
