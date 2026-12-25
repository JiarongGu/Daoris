using System.Text.Json;
using System.Text.Json.Nodes;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Runtime.Protocol;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime.Tests;

public sealed class HelperTests
{
    const string Door = "helper.start";

    [Theory]
    [InlineData("p", null, false, "day", false)]
    [InlineData("p", null, true, "day", true)]
    [InlineData("p", "day", false, "day", true)]
    [InlineData("p", "other", false, null, false, "another account")]
    [InlineData("q", null, true, "first", false)]
    [InlineData("q", "night", false, "night", true)]
    [InlineData("q", "off", false, null, false, "no account ready")]
    [InlineData("bare", null, true, null, false)]
    public async Task ForRun_keeps_the_attempt_home_only_on_its_provider(string provider, string? pin, bool pinned,
        string? account, bool selectedPin, string? refusal = null)
    {
        var settings = SettingsFile.Read(Host.Wiring.Core, """
            { "version": 1, "defaults": { "env": { "MODE": "build" } }, "accounts": {
              "p": [{ "name":"day", "env":{"HOME":"day"} }],
              "q": [{ "name":"first", "env":{"HOME":"first"} }, { "name":"night", "env":{"HOME":"night"} }] } }
            """, Scope.Machine);
        Given Resolve(Cast cast) => Given.Of(null, Profile.Resolve([settings], new(), "builder", cast), "revision");
        var attempt = Resolve(new("p", Account: pinned ? "day" : null));
        var request = new Cast(provider, "model", "high", pin);
        var run = await RuntimeService.ForRunAsync(attempt, request, cast =>
        {
            Assert.NotEqual(attempt.Cast.Provider, cast.Provider);
            return Task.FromResult<(Given?, string?)>((Resolve(cast), null));
        });
        if (refusal is not null) Assert.Contains(refusal, run.Refusal);
        else
        {
            Assert.Null(run.Refusal);
            Assert.Equal((request with { Account = account }, selectedPin), (run.Cast, run.Pinned));
            Assert.Equal(("build", account), (run.Env["MODE"], run.Env.GetValueOrDefault("HOME")));
            var expected = Profile.Resolve([settings], new(), "builder", request) with { Pinned = selectedPin };
            Assert.Equal(expected.GivenHash, run.GivenHash);
        }
    }

    /// <summary>A thread keeps the words it was offered while its effort changes, so they must be true at every level (note 207).</summary>
    [Fact]
    public void What_the_helper_door_tells_of_the_agents_does_not_follow_the_effort_at_work()
    {
        const string both = """[{"provider":"p","model":"m","effort":"high"},{"provider":"q"}]""";
        static string Told(string? effort, string model = "m", string next = both)
        {
            var settings = SettingsFile.Read(Host.Wiring.Core, $$$"""{"version":1,"roles":{"builder":{"cast":{"provider":"p","model":"m","next":{{{next}}} } } } }""", Scope.Machine);
            return RunDoor.Offered(Given.Of(null, Profile.Resolve([settings], new(), "builder", new("p", model, effort)), "revision"))[Door].Description;
        }

        var told = Assert.Single(new[] { null, "medium", "high" }.Select(effort => Told(effort)).Distinct());
        // The same model at a level the role names stays a choice, also while the agent is at that level itself.
        Assert.Contains("p m high", told);
        Assert.NotEqual(told, Told("medium", model: "other"));
        Assert.NotEqual(told, Told("medium", next: """[{"provider":"q"}]"""));
    }

    [Fact]
    public void A_stopped_root_waits_for_its_own_helper_to_settle_before_resuming()
    {
        var root = new SessionFact.Requested("s", "builder", new("w"), "/work", "build", null);
        var act = new ActId(1, 1, "review");
        var table = new SessionTable(StringComparer.Ordinal).Fold(root, 1)
            .Fold(new SessionFact.Entered("s", new(1, Entry.Instructions, "")), 2)
            .Fold(new SessionFact.Entered("s", new(2, Entry.Brief, root.Brief)), 3)
            .Fold(new SessionFact.ActIntended("s", act, ActClass.Door, Door, "", Catch.Decided), 4)
            .Fold(root with { Session = "h", Parent = new("s", act) }, 5)
            .Fold(new SessionFact.Became("s", SessionState.Stopped), 6);
        var resume = new Verb.Resume();
        Assert.Null(Machine.Refusal(table.Sessions[root.Session], resume));
        var refusal = Assert.IsType<Do.Refuse>(Machine.Refusal(table, root.Folder, root.Session));
        Assert.True(refusal.Settling);
        Assert.Contains("still settling", refusal.Why);
        Assert.False(Machine.Refusal(table, root.Folder, "other")?.Settling);
        table = table.Fold(new SessionFact.Became("h", SessionState.Done), 7);
        Assert.Null(Machine.Refusal(table, root.Folder, root.Session));
    }

    [Fact]
    public async Task Resume_reports_a_limit_stopped_root_still_settling_until_the_helper_returns()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        child.BeforeDispose = release.Task;
        var settings = Settings.Replace("\"defaults\": {", """ "defaults": { "onLimit":["stop"], """);
        await using var rig = await Rig.Open(settings, null, parent, child);
        var (id, _) = await StartHelper(rig, running: true);
        try
        {
            await rig.SayAndRun(id, "continue", 2);
            WaitFixture.Limit(parent, null);
            await rig.Until(Rig.Became(id, SessionState.Stopped));
            await child.Closing.Task.WaitAsync(Patience.Token);
            var answer = (await rig.Call(Resume, id)).Reply!.Message;
            Assert.Equal(Refused, answer.Kind);
            Assert.Contains("still settling", answer.Text);
            Assert.Equal(Value.Of(id), answer.Attrs["settling"]);
        }
        finally { release.TrySetResult(); }
        await rig.Until(Rig.Written(ActOutcome, id));
        Assert.Equal(CarriedOut, (await rig.Call(Resume, id)).Reply?.Message.Kind);
    }

    const string Settings = """
        {
          "version": 1,
          "roles": { "builder": {} },
          "doors": {
            "helper.start": { "kind": "act.helper.start@1", "is": "tool" },
            "hand_back": { "kind": "act.hand_back@1", "is": "tool" },
            "open": { "kind": "kernel.consumer.open", "is": "own" },
            "write": { "kind": "act.own.write@1", "is": "own" }
          },
          "defaults": { "cast": { "provider": "scripted", "model": "asked" }, "env": { "MODE": "build" },
                        "doors": { "open": "allow", "write": false } }
        }
        """;

    static Scripted Held(string provider = Rig.Provider) => new(provider, new TaskCompletionSource().Task);

    readonly Scripted parent = Held(), child = Held("second"), leaf = Held("third");

    async Task<(string Id, string Helper)> StartHelper(Rig rig, bool running = false)
    {
        var (id, _) = await rig.Start("build");
        var helper = await Spawn(rig, id, parent);
        if (running) await rig.Ran(helper, 1);
        return (id, helper);
    }

    async Task<(string Id, string Helper, string Nested)> Nested(Rig rig)
    {
        var (id, helper) = await StartHelper(rig);
        var nested = await Spawn(rig, helper, child, "third");
        await rig.Ran(nested, 1);
        return (id, helper, nested);
    }

    static async Task<string> Spawn(Rig rig, string id, Scripted driver, string provider = "second", string? account = null)
    {
        var ran = await rig.Ran(id, 1);
        var input = new JsonObject { ["brief"] = "review", ["provider"] = provider, ["effort"] = "high" };
        if (account is not null) input["account"] = account;
        driver.Current.Report(new Report.ActProposed(new(1, 1, "start"), ActClass.Door, Door, input.ToJsonString()));
        var start = (await rig.Until(m => m.Seq > ran.Seq && (m.Message.Kind == Requested || Rig.Written(ActOutcome, id)(m))))[^1];
        Assert.Equal(Requested, start.Message.Kind);
        await rig.Until(Rig.Became(id, SessionState.WaitingOnPerson), start.Seq);
        return start.Message.Subject;
    }

    static void Finish(Scripted driver, int turn = 1) =>
        driver.Current.Report(new Report.ActProposed(new(1, turn, "finish"), ActClass.Door, Session.HandBack, "reviewed"));

    [Fact]
    public async Task An_accepted_helper_handover_precedes_its_implicit_return()
    {
        var settings = Settings.Replace("\"doors\": {\n", """
            "doors": {
              "hand_over": { "kind": "act.hand_over@1", "is": "tool" },
            """ + "\n").Replace("\"model\": \"asked\"", """ "model": "asked", "next": [{"provider":"third"}] """);
        await using var rig = await Rig.Open(settings, null, parent, child, leaf);
        var (id, helper) = await StartHelper(rig, running: true);
        Assert.Contains(HandOverDoor, child.Starts.Single().Doors.Keys);
        child.Current.Text("still working");
        child.Current.Report(new Report.ActProposed(new(1, 1, "over"), ActClass.Door, HandOverDoor, """{"text":"finish this"}"""));
        var next = (await rig.Until(m => m.Message.Subject == helper && m.Message.Kind is Moved or Closed))[^1];
        Assert.Equal(Moved, next.Message.Kind);
        await rig.Ran(helper, 2);
        Assert.DoesNotContain(rig.Record(), Rig.Written(ActOutcome, id).Invoke);
        leaf.Current.Text("finished");
        leaf.Current.End("yielded");
        var result = (await rig.Until(Rig.Written(ActOutcome, id)))[^1];
        Assert.Contains("finished", result.Message.Body);
    }

    [Fact]
    public async Task A_resuming_helper_counts_during_attachment()
    {
        var settings = Settings.Replace("\"version\": 1", $"\"version\":1,\"accounts\":{Rig.Accounts}");
        await using var rig = await Rig.Open(settings, null, parent, child);
        var (_, helper) = await StartHelper(rig, running: true);
        await rig.Call(Stop, helper);
        var attaching = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Attached = _ => attaching.TrySetResult() ? release.Task.WaitAsync(Patience.Token) : Task.CompletedTask;
        var resume = rig.Call(Resume, helper);
        try
        {
            await attaching.Task.WaitAsync(Patience.Token);
            var other = await rig.Running("other");
            var load = Rig.Body(rig.Record().Single(Rig.Written(ConfigurationService.Prepare, other)));
            Assert.Contains(load.AsArray(), item => item!["provider"]!.ToString() == "second");
        }
        finally { release.TrySetResult(); }
        Assert.Equal(CarriedOut, (await resume).Reply?.Message.Kind);
    }

    [Fact]
    public async Task A_missing_steer_reply_cannot_block_a_helpers_hand_back_or_repeat_the_message()
    {
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var helper = new Scripted("second", new TaskCompletionSource().Task, midTurn: true) { Offering = _ => sent.TrySetResult() };
        await using var rig = await Rig.Open(Settings, null, parent, helper);
        var (id, session) = await StartHelper(rig, running: true);
        await rig.Call(Say, session, "one more thing");
        await sent.Task.WaitAsync(Patience.Token);
        await rig.Yield(session, helper.Current, "reviewed");
        rig.Clock.Now += Rig.Ending;
        var answer = await rig.Input(id, 2, parent).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal($"Helper {session}\nreviewed", answer.Text);
        Assert.Single(helper.Turns);
    }

    async Task FinishParent(Rig rig, string id)
    {
        await rig.SayAndRun(id, "finish", 2);
        Finish(parent, 2);
        await rig.Until(Rig.Became(id, SessionState.Done));
    }

    static string Pinned(bool disableSecond = false)
    {
        var settings = JsonNode.Parse(Settings)!;
        settings["defaults"]!["cast"]!["account"] = "spare";
        settings["accounts"] = JsonNode.Parse(Rig.Accounts);
        if (disableSecond) settings["accounts"]!["second"]![1]!["enabled"] = false;
        return settings.ToJsonString();
    }

    [Fact]
    public async Task A_failed_helper_request_releases_its_reserved_inbox_and_pending_lookup()
    {
        await using var rig = await Rig.Open(Settings, null, parent, child);
        var id = await rig.Running();
        string helper = "";
        Task<Life.Attempt?>? lookup = null;
        var pending = false;
        rig.Store.FailOnce(changes =>
        {
            if (changes.Messages.FirstOrDefault(m => m.Message.Kind == Requested) is not { } start) return false;
            helper = start.Message.Subject;
            lookup = rig.Service.AttemptAsync(helper);
            pending = !lookup.IsCompleted;
            return true;
        }, new InvalidOperationException("write failed"));
        parent.Current.Report(new Report.ActProposed(new(1, 1, "start"), ActClass.Door, Door, """{"brief":"review","provider":"second"}"""));
        await rig.Until(Rig.Became(id, SessionState.Stopped));
        Assert.True(pending);
        Assert.Null(rig.Service.LifeOf(helper));
        Assert.Null(await lookup!.WaitAsync(Patience.Token));
        Assert.Empty(child.Starts);
    }

    [Theory]
    [InlineData(Say)]
    [InlineData(Stop)]
    public async Task A_press_at_publication_reaches_the_helpers_original_inbox(string verb)
    {
        await using var rig = await Rig.Open(Settings, null, parent, child);
        var (id, _) = await rig.Start("build");
        Life? inbox = null;
        Task<Answer>? press = null;
        rig.Store.Wrote = row =>
        {
            if (row.Message.Kind != Requested) return;
            inbox = rig.Service.LifeOf(row.Message.Subject);
            press = rig.Call(verb, row.Message.Subject, "also test");
        };
        var helper = await Spawn(rig, id, parent);
        Assert.Same(rig.Service.LifeOf(helper), inbox);
        Assert.Equal(verb == Say ? Queued : CarriedOut, (await press!).Reply?.Message.Kind);
    }

    [Fact]
    public async Task Losing_the_parent_during_a_lookup_carries_both_the_active_and_queued_lookup()
    {
        await using var rig = await Rig.Open(Settings, drivers: parent);
        var id = await rig.Running("work");
        await rig.Yield(id, parent.Current);
        await using var again = await rig.Restart();
        var life = again.Service.LifeOf(id)!;
        again.Store.FailOnce(ConfigurationService.Prepare, new Rig.Recorded.Busy());
        var first = again.Service.AttemptAsync(id);
        await again.Clock.UntilWaiting(again.Clock.Now + again.Backoff, Patience.Token);
        var second = again.Service.AttemptAsync(id);
        life.Cancel();
        var attempts = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.NotNull(attempts[0]);
        Assert.Equal(attempts[0], attempts[1]);
    }

    [Fact]
    public async Task A_helper_launch_records_its_own_pin_and_home()
    {
        var settings = JsonNode.Parse(Pinned())!;
        settings["accounts"]!["second"]![0]!["enabled"] = true;
        await using var rig = await Rig.Open(settings.ToJsonString(), null, parent, child);
        var (id, _) = await rig.Start("build");
        var helper = await Spawn(rig, id, parent, account: "night");
        await rig.Ran(helper, 1);

        var start = Assert.Single(child.Starts);
        Assert.Equal(("second", "night", "high"), (start.Cast.Provider, start.Cast.Account, start.Cast.Effort));
        Assert.Equal(("/night", "build"), (start.Env["OTHER_HOME"], start.Env["MODE"]));
        Assert.False(start.Env.ContainsKey("WORK_HOME"));
        var consumer = Assert.Single(rig.Store.Load().Consumers, c => c.Attrs["session"] == Value.Of(helper));
        var owner = rig.Store.Load().Consumers.Single(c => c.Id == consumer.Parent);
        Assert.Equal(owner.Attrs["place"], consumer.Attrs["place"]);
        Assert.Equal((Value.Of("second"), Value.Of("night")), (consumer.Attrs["provider"], consumer.Attrs["account"]));
        Assert.Equal("night", Rig.Body(rig.Record().Single(Rig.Written(RunOpened, helper)))["cast"]!["account"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_helper_s_request_is_its_parent_session_s_and_not_the_person_s()
    {
        await using var rig = await Rig.Open(Settings, null, parent, child);
        var (id, helper) = await StartHelper(rig, running: true);
        var entries = Rig.Body((await rig.Call(Context, helper)).Reply!)["entries"]!.AsArray();
        Assert.Equal($"session:{id}", entries.Single(e => e!["source"]!.ToString() == "brief")!["author"]!.ToString());
    }

    [Theory]
    [InlineData("providerFailed", false)]
    [InlineData("limited", false)]
    [InlineData("limited", true)]
    public async Task An_unsuccessful_helper_turn_returns_its_reason_to_the_parent_after_run_close(string reason, bool change)
    {
        var settings = Settings.Replace("\"defaults\": {", """ "defaults": { "onLimit": ["stop"],""");
        await using var rig = await Rig.Open(reason == "limited" && !change ? settings : Settings, null, parent, child);
        var (id, helper) = await StartHelper(rig, running: true);
        child.Current.End(reason);
        Stored? answer = null;
        if (change)
        {
            await WaitFixture.Decision(rig, helper, Waiting);
            var stop = new Message(ChangeLimit, helper) { Key = "limit", Request = true, Deadline = rig.Clock.Now + Rig.Ending,
                Attrs = Attrs.None.With("onLimit", Value.List("stop")) };
            answer = (await rig.Window.CallAsync(stop).WaitAsync(Patience.Token)).Reply;
            Assert.Equal(CarriedOut, answer?.Message.Kind);
        }
        var close = (await rig.Until(Rig.Written(Closed, helper)))[^1];
        if (change) Assert.True(close.Seq < answer!.Seq);
        Assert.True(rig.Record().Single(Rig.Written(RunClosed, helper)).Seq < close.Seq);
        Assert.Equal($"Helper {helper}\n{reason}", (await rig.Input(id, 2, parent)).Text);
    }

    [Fact]
    public async Task A_parked_limit_stop_records_its_key_and_waits_for_the_helpers_child()
    {
        await using var rig = await Rig.Open(Settings, null, parent, child, leaf);
        var (_, helper, nested) = await Nested(rig);
        await rig.SayAndRun(helper, "more", 2);
        child.Current.End("limited");
        await WaitFixture.Decision(rig, helper, Waiting);
        await WaitFixture.Park(rig, helper);
        var stop = new Message(ChangeLimit, helper) { Key = "limit", Request = true, Deadline = rig.Clock.Now + Rig.Ending,
            Attrs = Attrs.None.With("onLimit", Value.List("stop")) };
        var answer = await rig.Window.CallAsync(stop).WaitAsync(Patience.Token);
        Assert.Equal(CarriedOut, answer.Reply?.Message.Kind);
        var record = await rig.Until(Rig.Written(ActOutcome, helper));
        Assert.True(record[^1].Seq < answer.Reply!.Seq);
        var accepted = record.Single(Rig.Became(helper, SessionState.Stopped));
        Assert.Equal((answer.Seq, stop.Key), (accepted.Message.Re, Rig.Body(accepted)["stopKey"]?.ToString()));
    }

    [Theory, ClassData(typeof(Both))]
    public async Task A_helpers_automatic_move_or_explicit_pin_survives_restart_independently_of_its_parent(bool pinned)
    {
        var settings = JsonNode.Parse(Settings)!;
        settings["accounts"] = JsonNode.Parse(Rig.Accounts);
        await using var rig = await Rig.Open(settings.ToJsonString(), drivers: parent);
        var (id, _) = await rig.Start("build");
        var helper = await Spawn(rig, id, parent, Rig.Provider, pinned ? "day" : null);
        await rig.Ran(helper, 1);
        if (pinned) settings["defaults"]!["cast"]!["account"] = "spare";
        else
        {
            parent.Current.End("limited");
            await WaitFixture.Decision(rig, helper, Moved);
            await rig.Ran(helper, 2);
            var consumers = rig.Store.Load().Consumers;
            var owner = consumers.Single(c => c.Attrs["session"] == Value.Of(id));
            var moved = consumers.Single(c => c.Attrs["session"] == Value.Of(helper));
            Assert.Equal(owner.Id, moved.Parent);
            Assert.Equal(owner.Attrs["place"], moved.Attrs["place"]);
            Assert.Equal(Value.Of("day"), owner.Attrs["account"]);
            Assert.Equal(Value.Of("spare"), moved.Attrs["account"]);
            Assert.Equal("/spare", parent.Starts.Last().Env["WORK_HOME"]);
        }
        await using var again = await rig.Restart(machine: pinned ? settings.ToJsonString() : null);
        await again.Ran(helper, pinned ? 2 : 3);
        var explanation = again.Record().Last(Rig.Written(ConfigurationService.Explain, helper));
        Assert.Equal(pinned ? null : Value.Of("automatic"), explanation.Message.Attrs["selection"]);
        Assert.Equal(pinned, Rig.Body(again.Record().Last(Rig.Written(RunOpened, helper)))["pinned"]!.GetValue<bool>());
        var recovered = parent.Starts.Last(s => s.Session == helper);
        Assert.Equal(pinned ? ("day", "/day") : ("spare", "/spare"), (recovered.Cast.Account, recovered.Env["WORK_HOME"]));
    }

    [Fact]
    public async Task A_helper_with_a_refused_account_closes_before_launch()
    {
        await using var rig = await Rig.Open(Pinned(disableSecond: true), null, parent, child);
        var (id, _) = await rig.Start("build");
        var helper = await Spawn(rig, id, parent);
        var result = (await rig.Until(m => Rig.Written(Closed, helper)(m) || Rig.Written(RunOpened, helper)(m)))[^1];
        Assert.Equal(Closed, result.Message.Kind);
        var failure = Rig.Body(result)["failed"]!.GetValue<string>();
        Assert.Contains("no account ready", failure);
        Assert.DoesNotContain("summary", failure);
        Assert.DoesNotContain(parent.Starts.Concat(child.Starts), s => s.Session == helper);
    }

    [Fact]
    public void The_door_takes_a_brief_and_a_whole_cast_with_no_role_or_place_override()
    {
        var door = RunDoor.Of(Door, new(HelperStart, DoorIs.Tool, Cell.Allow));
        Assert.True(door.InputSchema.GetProperty("properties").TryGetProperty("brief", out _));
        Assert.True(door.InputSchema.GetProperty("properties").TryGetProperty("account", out _));
        var args = JsonSerializer.SerializeToElement(new { brief = "review", provider = "second", model = "asked", effort = "high", account = "night" });
        Assert.Equal(args.GetRawText(), door.ReadInput(args));
        Assert.Throws<JsonException>(() => door.ReadInput(JsonSerializer.SerializeToElement(new { brief = "review", role = "other" })));
        Assert.Throws<JsonException>(() => door.ReadInput(JsonSerializer.SerializeToElement(new { brief = "review", model = "asked" })));
        Assert.Throws<JsonException>(() => door.ReadInput(JsonSerializer.SerializeToElement(new { brief = "review", account = "night" })));
    }

    [Fact]
    public async Task The_parent_opens_the_consumer_and_its_rules_still_judge_the_child_on_another_driver()
    {
        var settings = Settings.Replace("\"allow\"", "\"ask\"").Replace("\"defaults\": {", """ "defaults": { "instructions":"Follow the plan.", """);
        await using var rig = await Rig.Open(settings, null, parent, child);
        await rig.Window.DeclareAndJoinAsync("gate.watch", [Kinds.Ask], fromStart: false);
        var id = await rig.Running();
        parent.Current.Text("only in the parent");
        var helper = await Spawn(rig, id, parent);
        var ask = await rig.Asked();
        var opened = (await rig.Until(Rig.Written(Opened, id)))[^1];
        Assert.Equal(Kinds.ConsumerOpen, Rig.Body(ask.Message)["kind"]!.GetValue<string>());
        var held = Rig.Body((await rig.Until(m => m.Message.Kind == Kinds.Ask))[^1]);
        Assert.Equal(Rig.Body(opened)["consumer"]!.GetValue<long>(), held["from"]!.GetValue<long>());
        Assert.Equal("helper", JsonDocument.Parse(held["body"]!.GetValue<string>()).RootElement.GetProperty("attrs").GetProperty("kind").GetString());
        await rig.Answer(ask, "once");
        await rig.Ran(helper, 1);
        var start = Assert.Single(child.Starts);
        var original = Assert.Single(parent.Starts);
        Assert.Equal(new Cast("second", child.Ran.Model, "high"), start.Cast);
        Assert.Equal((original.Folder, original.Own), (start.Folder, start.Own));
        Assert.Equal(original.Env, start.Env);
        Assert.Equal(original.Doors.Keys, start.Doors.Keys);
        Assert.Equal(Entry.Instructions, Assert.Single(start.Window).Kind);
        Assert.Equal(original.Window[0].Text, start.Window.Single().Text);
        Assert.StartsWith("Follow the plan.", original.Window[0].Text);
        Assert.Equal("review", Assert.Single(child.Turns).Input.Text);
        child.Current.Report(new Report.ActProposed(new(1, 1, "write"), ActClass.Write, null, "edit") { NeedsDecision = true });
        var denied = (await rig.Until(Rig.Written(ActOutcome, helper)))[^1];
        Assert.Equal("refused", Rig.Body(denied)["end"]!.GetValue<string>());
    }

    [Fact]
    public async Task Only_direct_work_reaches_the_helper_and_its_result_waits_behind_a_running_parent_turn()
    {
        var settings = Settings.Replace("\"defaults\": {", """
            "queues": { "reviews": "work.review@1" }, "defaults": { "queues": { "reviews": true },
            """);
        await using var rig = await Rig.Open(settings, null, parent, child);
        var (id, helper) = await StartHelper(rig);
        await rig.SayAndRun(id, "more", 2);
        await rig.Ran(helper, 1);
        var opened = Rig.Body((await rig.Until(Rig.Written(Opened, helper)))[^1]);
        var role = rig.Call("work.review@1", body: "role");
        await rig.Until(m => m.Message.Kind == "work.review@1");
        await rig.Call(Interrupt, helper);
        await rig.Until(Rig.Became(helper, SessionState.WaitingOnPerson));
        var work = rig.Window.CallAsync(new Message(WorkAsk, helper)
        {
            Request = true, Deadline = rig.Clock.Now + Rig.DirectLease, About = opened["consumer"]!.GetValue<long>(), Body = "question",
        }).WaitAsync(Patience.Token);
        Assert.Equal("question", (await rig.Input(helper, 2, child)).Text);
        Assert.False(opened["serves"]!.GetValue<bool>());
        Finish(child, 2);
        Assert.Equal(WorkAnswer, (await work).Reply?.Message.Kind);
        await rig.Until(Rig.Written(ActOutcome, id));
        parent.Current.End("yielded");
        await rig.Ran(id, 3);
        Assert.Equal(["build", "more", $"Helper {helper}\nreviewed"], parent.Turns.Select(t => t.Input.Text));
        parent.Current.End("yielded");
        Assert.Equal("role", (await rig.Input(id, 4, parent)).Text);
        parent.Current.End("yielded");
        Assert.Equal(WorkAnswer, (await role).Reply?.Message.Kind);
    }

    [Theory, ClassData(typeof(Both))]
    public async Task Recovery_closes_a_stopped_tree_parent_first_and_returns_each_close_descendants_first(bool denyWithdrawal)
    {
        var settings = Settings.Replace("\"defaults\": {", """
            "queues": { "reviews": "work.ask.reviewer@1" }, "defaults": {
            """);
        var store = new Rig.Recorded { Deny = denyWithdrawal ? Kinds.WithdrawFor : null };
        await using var rig = await Rig.Open(store, settings, null, [parent, child, leaf]);
        var (id, helper, nested) = await Nested(rig);
        var body = JsonSerializer.Serialize(new { text = "check?", role = "reviewer", deadline = rig.Clock.Now.AddHours(1) });
        leaf.Current.Report(new Report.ActProposed(new(1, 1, "q"), ActClass.Door, Session.Ask, body));
        var work = (await rig.Until(m => m.Message.Kind == "work.ask.reviewer@1"))[^1];
        await rig.RuntimeHandle.SendAdmittedAsync(new SessionFact.Became(id, SessionState.Stopped).ToMessage());

        await using var again = await rig.Restart();
        var close = Assert.Single(rig.Store.Commits, c => c.Messages.Any(Rig.Written(Closed, nested)));
        Assert.Equal(denyWithdrawal ? null : Kinds.Ended, close.Closed.GetValueOrDefault(work.Seq)?.Word);
        var facts = again.Record().Where(m => m.Seq > work.Seq && m.Message.Kind is Closed or ActOutcome).ToArray();
        Assert.Equal([helper, nested, helper, id], facts.Select(m => m.Message.Subject));
        Assert.Equal(facts[1].Seq, facts[2].Message.Re);
        Assert.Equal(facts[0].Seq, facts[3].Message.Re);
    }

    [Fact]
    public async Task A_helper_held_by_interrupt_completes_direct_work_but_only_returns_after_a_message()
    {
        await using var rig = await Rig.Open(Settings, null, parent, child);
        var (id, helper) = await StartHelper(rig, running: true);
        await rig.Call(Interrupt, helper);
        var work = rig.Window.CallAsync(new Message(WorkAsk, helper)
        {
            Request = true, Deadline = rig.Clock.Now + Rig.DirectLease, About = WaitFixture.Consumer(rig, helper), Body = "question",
        });
        await rig.Ran(helper, 2);
        child.Current.End("yielded");
        Assert.Equal(WorkAnswer, (await work.WaitAsync(Patience.Token)).Reply?.Message.Kind);
        Assert.Equal(Queued, (await rig.Call(Say, helper, "finish")).Reply?.Message.Kind);
        await rig.Ran(helper, 3);
        child.Current.Text("reviewed");
        child.Current.Thought("later");
        child.Current.End("yielded");
        Assert.Equal($"Helper {helper}\nreviewed", (await rig.Input(id, 2, parent)).Text);
    }

    [Theory, ClassData(typeof(Both))]
    public async Task A_door_settled_during_a_summary_returns_the_helper_unless_interrupted(bool interrupt)
    {
        await using var rig = await Rig.Open(Settings, new Policy(Rig.Ending) { Retain = 1 }, parent, child);
        var (id, helper) = await StartHelper(rig);
        var door = await rig.Build(child, helper);
        child.Current.Text("earlier");
        await rig.Call(Say, helper, "next");
        child.Current.End("yielded");
        await rig.Ran(helper, 2);
        child.Current.Text("result");
        child.Current.Fill(200_000, 200_000);
        child.Current.End("yielded");
        Assert.Equal(Entry.Summarise, (await rig.Input(helper, 3, child)).Kind);
        await rig.Window.Acknowledge(door.Receipt, new Message(Done, helper));
        var outcome = (await rig.Until(Rig.Written(ActOutcome, helper)))[^1];
        if (interrupt)
        {
            await rig.Call(Interrupt, helper);
            await rig.Until(Rig.Became(helper, SessionState.WaitingOnPerson), outcome.Seq);
        }
        else
        {
            child.Current.End("yielded");
            Assert.Equal($"Helper {helper}\nresult", (await rig.Input(id, 2, parent)).Text);
        }
    }

    [Fact]
    public async Task A_parent_receives_the_close_while_an_ordinary_door_is_still_out()
    {
        await using var rig = await Rig.Open(Settings, null, parent, child);
        var (id, helper) = await StartHelper(rig);
        var door = await rig.Build(child, helper);
        Finish(child);
        var close = (await rig.Until(Rig.Written(Closed, helper)))[^1];
        await rig.Call(Interrupt, helper);
        await rig.Call(Say, id, "next");
        Assert.Equal($"Helper {helper}\nreviewed", (await rig.Input(id, 2, parent)).Text);
        Assert.Equal(close.Seq, (await rig.Until(Rig.Written(ActOutcome, id)))[^1].Message.Re);
        await rig.Window.Acknowledge(door.Receipt, new Message(Done, helper));
    }

    [Fact]
    public async Task The_last_recovered_door_closes_and_releases_a_yielded_helper()
    {
        await using var rig = await Rig.Open(Settings, null, parent, child);
        var (id, helper) = await StartHelper(rig);
        var door = await rig.Build(child, helper);
        await rig.Yield(helper, child.Current);
        await rig.FinishBuildAndDrop(door);

        await using var again = await rig.Restart();
        await again.Ran(id, 2);
        var record = again.Record();
        var opened = record.Last(Rig.Written(Opened, helper));
        Assert.True(opened.Seq < record.Single(Rig.Written(Closed, helper)).Seq);
        var consumer = Value.Of(Rig.Body(opened)["consumer"]!.GetValue<long>());
        bool Released(Stored m) => m.Message.Kind == Kinds.ConsumerEnded && m.Message.Attrs["consumer"] == consumer;
        if (!record.Any(Released)) await again.Until(Released);
        Assert.Single(child.Starts);
    }

    [Fact]
    public async Task An_attachment_failure_returns_the_recorded_close_to_the_parent()
    {
        await using var rig = await Rig.Open(Settings, null, parent, child);
        var id = await rig.Running();
        rig.Attached = _ => throw new OperationCanceledException("attachment lost");
        var helper = await Spawn(rig, id, parent);
        await rig.Call(Interrupt, helper);
        await rig.Call(Say, id, "next");
        Assert.Equal($"Helper {helper}\nattachment lost", (await rig.Input(id, 2, parent)).Text);
        Assert.Equal(rig.Record().Single(Rig.Written(Closed, helper)).Seq, rig.Record().Single(Rig.Written(ActOutcome, id)).Message.Re);
        await using var again = await rig.Restart();
        Assert.Single(again.Record(), Rig.Written(Closed, helper).Invoke);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Stop_or_shutdown_ends_a_late_consumer_before_it_can_open(bool shutdown, bool cancellable)
    {
        await using var rig = await Rig.Open(Settings, null, parent, child);
        var id = await rig.Running();
        var attached = new TaskCompletionSource<(long Consumer, CancellationToken Until)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Attached = opening =>
        {
            attached.SetResult(opening);
            return cancellable ? resume.Task.WaitAsync(opening.Until) : resume.Task;
        };
        var helper = await Spawn(rig, id, parent);
        var (late, until) = await attached.Task.WaitAsync(Patience.Token);
        rig.Attached = null;
        var stopping = shutdown ? null : rig.Call(Stop, helper);
        try
        {
            if (cancellable) Assert.True(until.CanBeCanceled);
            if (shutdown)
            {
                rig.RequestStop();
                await parent.Disposed.Task.WaitAsync(Patience.Token);
            }
            else await rig.Call(Context, id);
            if (cancellable)
            {
                await ((Task?)stopping ?? rig.RuntimeEnded).WaitAsync(TimeSpan.FromSeconds(10));
                Assert.True(until.IsCancellationRequested);
            }
        }
        finally { resume.SetResult(); }
        if (stopping is null) await rig.Stop();
        else Assert.Equal(CarriedOut, (await stopping).Reply?.Message.Kind);
        var marker = await rig.RuntimeHandle.SendAdmittedAsync(new Message(WorkReady, id));
        var facts = await rig.Until(m => m.Seq == marker.Seq);
        Assert.Contains(facts, m => m.Message.Kind == Kinds.ConsumerEnded && m.Message.Attrs["consumer"] == Value.Of(late));
        Assert.DoesNotContain(facts, m => Rig.Written(Opened, helper)(m) && Rig.Body(m)["consumer"]!.GetValue<long>() == late);
    }

    [Fact]
    public async Task A_failed_delete_still_retries_the_helper_outcome_after_a_withdrawn_stop()
    {
        await using var rig = await Rig.Open(new Rig.Recorded { Deny = HalProtocol.Delete }, Settings, new(Rig.Ending, Whole: 1), [parent, child]);
        var (id, helper) = await StartHelper(rig, running: true);
        rig.Clock.Now += rig.Park;
        await rig.Until(Rig.Written(RunClosed, id));

        // The parked parent answers stop in the same unit as the helper outcome. Withdraw before that answer.
        using var withdraw = new CancellationTokenSource();
        rig.Store.Wrote = m => { if (Rig.Written(Closed, helper)(m)) withdraw.Cancel(); };
        var stop = new Message(Stop, id) { Request = true, Deadline = rig.Clock.Now + Rig.DirectLease };
        Assert.Equal(Kinds.Ended, (await rig.Window.CallAsync(stop, cancel: withdraw.Token).WaitAsync(Patience.Token)).Word);

        var last = (await rig.Until(m => Rig.Written(ActOutcome, id)(m) || Rig.Written(Closed, id)(m)))[^1];
        Assert.Contains(rig.Record(), m => m.Message.Kind == HalProtocol.Delete);
        Assert.Equal(ActOutcome, last.Message.Kind);
    }

    [Fact]
    public async Task A_parent_stop_withdraws_a_held_consumer_open()
    {
        await using var rig = await Rig.Open(Settings.Replace("\"allow\"", "\"ask\""), drivers: parent);
        var (id, helper) = await StartHelper(rig);
        var held = await rig.Asked();
        Assert.Equal(CarriedOut, (await rig.Call(Stop, id)).Reply?.Message.Kind);
        var facts = await rig.Until(Rig.Written(Closed, helper));
        Assert.DoesNotContain(facts, Rig.Written(Opened, helper).Invoke);
        await held.Closed.WaitAsync(Patience.Token);
    }

    [Fact]
    public async Task A_policy_change_before_stop_waits_for_the_recovering_helpers_cast()
    {
        await using var rig = await Rig.Open(Settings, null, parent, child);
        var (_, helper) = await StartHelper(rig, running: true);
        child.Current.End("limited");
        await WaitFixture.Decision(rig, helper, Waiting);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var again = await rig.Restart(attached: _ => resume.Task);
        var change = again.Window.CallAsync(new Message(ChangeLimit, helper) { Request = true, Deadline = again.Clock.Now + Rig.Ending,
            Attrs = Attrs.None.With("onLimit", Value.List("agent", "wait")) });
        var stop = again.Call(Stop, helper);
        try { await again.Call(Context, helper); }
        finally { resume.SetResult(); }
        var changed = (await change.WaitAsync(Patience.Token)).Reply!;
        Assert.Equal(CarriedOut, changed.Message.Kind);
        Assert.True(changed.Seq < (await stop).Reply!.Seq);
        Assert.Contains(again.Record(), Rig.Became(helper, SessionState.Stopped).Invoke);
    }

    [Fact]
    public async Task Stopping_a_recovering_helper_during_explain_keeps_it_resumable()
    {
        await using var rig = await Rig.Open(Settings, null, parent, child);
        var (_, helper) = await StartHelper(rig, running: true);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var again = await rig.Restart(attached: _ => { attached.TrySetResult(); return resume.Task; });
        try
        {
            await attached.Task.WaitAsync(Patience.Token);
            await again.DropConfiguration();
            await again.Window.DeclareAndJoinAsync("held", [ConfigurationService.Explain], 1, Rig.QueueLease);
        }
        finally { resume.SetResult(); }
        var explain = await again.Asked(kind: ConfigurationService.Explain);
        var stop = await again.Call(Stop, helper);
        await again.DropRuntime();
        Assert.True(explain.Ended.IsCancellationRequested);
        Assert.Equal(CarriedOut, stop.Reply?.Message.Kind);
        Assert.True(Rig.Became(helper, SessionState.Stopped)(again.Record().Last(Rig.Written(Became, helper))));
    }

    [Theory, ClassData(typeof(Both))]
    public async Task Stopping_the_helper_during_its_open_leaves_the_brief_for_resume_under_the_same_parent(bool backoff)
    {
        var settings = Settings.Replace("\"defaults\": {", """ "defaults": { "instructions":"Follow the plan.", """);
        var policy = new Policy(Rig.Ending) { Backoff = Testing.FakeClock.Retry * 2 };
        await using var rig = await Rig.Open(backoff ? settings : settings.Replace("\"allow\"", "\"ask\""), policy, parent, child);
        var id = await rig.Running();
        if (backoff) rig.Store.FailOnce(Kinds.ConsumerOpen, new Rig.Recorded.Busy());
        var spawning = Spawn(rig, id, parent);
        if (backoff)
        {
            await rig.Clock.UntilWaiting(rig.Clock.Now + rig.Backoff, Patience.Token);
            // The failed batch can park the watch that Spawn reads. Let the kernel retry before the helper retries.
            var due = rig.Clock.Now + Testing.FakeClock.Retry;
            if (!spawning.IsCompleted && await Task.WhenAny(spawning, rig.Clock.UntilWaiting(due, Patience.Token)) != spawning)
                rig.Clock.Now = due;
        }
        var helper = await spawning;
        var first = backoff ? null : await rig.Asked();
        var sent = rig.Call(Say, helper, "more");
        var stopping = rig.Call(Stop, helper);
        await rig.Call(Context, id);
        if (first is not null) await rig.Answer(first, "once");
        Assert.Equal(Queued, (await sent).Reply?.Message.Kind);
        Assert.Equal(CarriedOut, (await stopping).Reply?.Message.Kind);
        var stopped = await rig.Until(Rig.Became(helper, SessionState.Stopped));
        Assert.DoesNotContain(stopped, Rig.Written(Opened, helper).Invoke);
        Assert.Single(stopped, Rig.Written(Entered, helper).Invoke);
        var context = Rig.Body((await rig.Call(Context, helper)).Reply!);
        Assert.Equal("more", Assert.Single(context["waiting"]!.AsArray())!["text"]!.ToString());
        var resume = rig.Call(Resume, helper);
        if (first is not null) await rig.Answer(await rig.Asked(first.Message.Seq), "once");
        Assert.Equal(CarriedOut, (await resume).Reply?.Message.Kind);
        await rig.Ran(helper, 1);
        Assert.StartsWith("Follow the plan.", Assert.Single(Assert.Single(child.Starts).Window).Text);
        Assert.Equal("review", Assert.Single(child.Turns).Input.Text);
        child.Current.End("yielded");
        await rig.Ran(helper, 2);
        Assert.Equal(("more", 3), (child.Turns.Last().Input.Text, child.Turns.Last().Input.N));
        Finish(child, 2);
        Assert.Equal($"Helper {helper}\nreviewed", (await rig.Input(id, 2, parent)).Text);
    }

    [Fact]
    public async Task A_helper_stopped_mid_turn_and_resumed_without_input_still_waits_for_the_person_after_restart()
    {
        await using var rig = await Rig.Open(Settings, null, parent, child);
        var (id, helper) = await StartHelper(rig, running: true);
        Assert.Equal(CarriedOut, (await rig.Call(Stop, helper)).Reply?.Message.Kind);
        Assert.Equal(CarriedOut, (await rig.Call(Resume, helper)).Reply?.Message.Kind);
        await rig.Until(Rig.Became(helper, SessionState.WaitingOnPerson));

        await using var again = await rig.Restart();
        Assert.DoesNotContain(again.Record(), m => m.Message.Kind == Closed);
        await again.HalHandle.CallAsync(new Message(Say, helper)
            { Request = true, Deadline = again.Clock.Now + Rig.Ending, Body = "status" }).WaitAsync(Patience.Token);
        var turn = await again.Ran(helper, 2);
        child.Current.End("yielded");
        var idle = await again.Until(m => m.Seq > turn.Seq && (Rig.Written(Closed, helper)(m) || Rig.Became(helper, SessionState.WaitingOnPerson)(m)));
        Assert.Equal(Became, idle[^1].Message.Kind);
        Assert.Equal(Queued, (await again.Call(Say, helper, "finish")).Reply?.Message.Kind);
        Assert.Equal("finish", (await again.Input(helper, 3, child)).Text);
    }

    [Fact]
    public async Task A_queued_helper_gets_the_parked_parents_place_and_its_close_wakes_the_parent_with_one_late_outcome()
    {
        var policy = new Policy(Rig.Ending, Whole: 12);
        await using var rig = await Rig.Open(Settings, policy, parent, new Scripted("second"));
        rig.Load.MemoryAvailable = 0;
        var (id, helper) = await StartHelper(rig);
        await rig.Until(Rig.Became(helper, SessionState.Queued));
        await rig.Call(Interrupt, id);
        rig.Clock.Now += policy.Park;
        var ran = await rig.Ran(id, 2);
        var facts = await rig.Until(m => m.Seq == ran.Seq);
        var closed = facts.Single(Rig.Written(Closed, helper));
        var outcome = facts.Single(Rig.Written(ActOutcome, id));
        Assert.Equal(closed.Seq, outcome.Message.Re);
        Assert.Equal("start", Rig.Body(outcome)["act"]!["id"]!.GetValue<string>());
        Assert.Equal(helper, parent.Starts.Last().Window.Single(e => e.Call?.Door == Door).Text);
        var path = Rig.Body(outcome)["result"]!["kept"]!.GetValue<string>();
        Assert.Contains(path, parent.Turns.Last().Input.Text);
        Assert.Equal($"Helper {helper}\n{Scripted.Result}", System.Text.Encoding.UTF8.GetString((await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / path))!));
    }

    [Theory, ClassData(typeof(Both))]
    public async Task A_parent_stop_or_hand_back_closes_all_descendants_and_only_resume_delivers_a_stopped_parents_input(bool stop)
    {
        await using var rig = await Rig.Open(Settings, null, parent, child, leaf);
        var (id, helper, nested) = await Nested(rig);
        if (stop) Assert.Equal(CarriedOut, (await rig.Call(Stop, id)).Reply?.Message.Kind);
        else await FinishParent(rig, id);
        bool Returned(Stored m, string owner) => Rig.Written(ActOutcome, owner)(m) && Rig.Body(m)["act"]!["id"]!.GetValue<string>() == "start";
        foreach (var (descendant, owner) in new[] { (nested, helper), (helper, id) })
        {
            var facts = await rig.Until(m => Returned(m, owner));
            var consumer = Rig.Body(facts.Single(Rig.Written(Opened, descendant)))["consumer"]!.GetValue<long>();
            Assert.Equal(facts.Single(Rig.Written(Closed, descendant)).Seq, facts[^1].Message.Re);
            var ended = (await rig.Until(m => m.Message.Kind == Kinds.ConsumerEnded && m.Message.Attrs["consumer"] == Value.Of(consumer)))[^1];
            Assert.Equal(Value.Of("released"), ended.Message.Attrs["reason"]);
        }
        await leaf.Disposed.Task.WaitAsync(Patience.Token);
        Assert.Equal(stop ? 1 : 2, parent.Turns.Count);
        Assert.Equal(Refused, (await rig.Call(Resume, nested)).Reply?.Message.Kind);
        if (!stop) return;
        Assert.Equal(CarriedOut, (await rig.Call(Resume, id)).Reply?.Message.Kind);
        Assert.Equal($"Helper {helper}\nparent session {id} ended or stopped", (await rig.Input(id, 2, parent)).Text);
    }

    async Task<(string Id, string Helper)> DisposingHelper(Rig rig, Task release)
    {
        child.BeforeDispose = release;
        var (id, helper) = await StartHelper(rig, running: true);
        child.Current.Report(new Report.RunEnded("fell"));
        await child.Closing.Task.WaitAsync(Patience.Token);
        return (id, helper);
    }

    [Theory]
    [InlineData("live")]
    [InlineData("restart")]
    [InlineData("parent")]
    [InlineData("child")]
    [InlineData("return")]
    public async Task Stopping_a_helper_during_disposal_then_its_parent_answers_both_after_their_runs_close(string loss)
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var rig = await Rig.Open(Settings, null, parent, child);
        var (id, helper) = await DisposingHelper(rig, release.Task);
        var stop = new Message(Stop, helper) { Request = true, Key = "child", Deadline = rig.Clock.Now + Rig.Ending };
        var first = rig.Window.CallAsync(stop);
        await rig.Until(Rig.Became(helper, SessionState.Stopping));
        var replay = rig.Window.CallAsync(stop);
        var parentStop = stop with { Subject = id, Key = "parent" };
        var owner = rig.Window.CallAsync(parentStop);
        Task<Rig>? reopening = null;
        try
        {
            await rig.Until(Rig.Became(id, SessionState.Stopped));
            Assert.False(replay.IsCompleted || owner.IsCompleted);
            if (loss == "restart") reopening = rig.Restart();
            if (loss == "parent") rig.Service.LifeOf(id)!.Cancel();
            if (loss == "child") rig.Service.LifeOf(helper)!.Cancel();
            if (loss == "return") rig.Store.FailOnce(ActOutcome, new InvalidOperationException("return failed"));
        }
        finally { release.TrySetResult(); }
        await using var again = reopening is null ? null : await reopening.WaitAsync(Patience.Token);
        if (again is not null)
            (first, replay, owner) = (again.Window.CallAsync(stop), again.Window.CallAsync(stop), again.Window.CallAsync(parentStop));
        if (loss == "return")
        {
            await rig.Until(m => m.Message.Subject == id && m.Message.Kind is ActOutcome or Closed).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.DoesNotContain(rig.Record(), Rig.Written(Closed, id).Invoke);
        }
        var answers = await Task.WhenAll(first, replay, owner).WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(answers[0].Reply?.Seq, answers[1].Reply?.Seq);
        Assert.All(answers, a => Assert.Equal(CarriedOut, a.Reply?.Message.Kind));
        var facts = rig.Record();
        Assert.True(facts.Single(Rig.Written(RunClosed, helper)).Seq < answers[0].Reply!.Seq);
        Assert.True(facts.Single(Rig.Written(ActOutcome, id)).Seq < answers[2].Reply!.Seq);
    }

    [Fact]
    public async Task A_parent_finishing_during_cleanup_ends_the_helper_without_rewriting_its_death()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var rig = await Rig.Open(Settings, null, parent, child);
        var (id, helper) = await DisposingHelper(rig, release.Task);
        try
        {
            await FinishParent(rig, id);
            await rig.Call(Interrupt, id); // The parent has notified its children.
        }
        finally { release.TrySetResult(); }
        var close = (await rig.Until(Rig.Written(RunClosed, helper)))[^1];
        Assert.Equal("death", Rig.Body(close)["cause"]!.ToString());
        var failed = Assert.Single(rig.Record(), Rig.Written(Closed, helper).Invoke);
        Assert.Contains($"parent session {id}", Rig.Body(failed)["failed"]!.ToString());
    }

    [Fact]
    public async Task Resuming_a_direct_question_leaves_the_parent_free_to_open_its_helper()
    {
        await using var rig = await Rig.Open(Settings, null, parent, child);
        const string folder = "/work/chosen folder";
        var (id, _) = await rig.Start("build", folder: folder);
        var helper = await Spawn(rig, id, parent);
        await rig.Ran(helper, 1);
        await rig.Call(Interrupt, helper);
        await rig.Until(Rig.Became(helper, SessionState.WaitingOnPerson));
        await rig.SayAndRun(id, "ask", 2);
        var ask = JsonSerializer.Serialize(new { text = "checked?", session = helper, deadline = rig.Clock.Now.AddHours(1) });
        parent.Current.Report(new Report.ActProposed(new(1, 2, "q"), ActClass.Door, Session.Ask, ask));
        await rig.Ran(helper, 2);

        await using var again = await rig.Restart();
        Assert.Equal(Entry.Continue, Rig.Body(again.Record().Last(Rig.Written(Entered, helper)))["entry"]!["kind"]!.GetValue<string>());
        await again.Ran(helper, 3);
        child.Current.End("yielded");
        await again.Ran(id, 3);
        Assert.All(parent.Starts.Concat(child.Starts), start => Assert.Equal(folder, start.Folder));
        var conflict = await again.Window.CallAsync(again.Starting("other", folder: folder)).WaitAsync(Patience.Token);
        Assert.Equal(Refused, conflict.Reply?.Message.Kind);
        Assert.Contains(id, conflict.Reply!.Message.Text);
        Assert.Single(again.Record(), Rig.Written(WorkAsk, helper).Invoke);
        Assert.Equal(Entry.Answer, parent.Turns.Last().Input.Kind);
    }

    [Theory]
    [InlineData("once")]
    [InlineData("refuse")]
    public async Task A_nested_open_waits_through_its_parents_prepare_and_returns_any_refusal(string answer)
    {
        await using var rig = await Rig.Open(Settings, null, parent, child, leaf);
        var (id, helper, nested) = await Nested(rig);

        await using var again = await rig.Restart(machine: Settings.Replace("\"allow\"", "\"ask\""), runtimeLease: Rig.Ending);
        var held = await again.Asked();
        // The parent's approval can outlive a runtime lease. Its lookup has no retry timer.
        again.Clock.Now += Rig.Ending;
        await again.Answer(held, "once");
        var next = (await again.Until(m => m.Seq > held.Message.Seq && m.Message.Kind is ConfigurationService.Ask or Closed))[^1];
        Assert.True(next.Message.Kind == ConfigurationService.Ask, next.Message.Body);
        await again.Answer(await again.Asked(held.Message.Seq), answer);
        if (answer == "once")
        {
            Assert.Equal(Entry.Continue, (await again.Input(nested, 2, leaf)).Kind);
            return;
        }
        var failed = Rig.Body((await again.Until(Rig.Written(Closed, nested)))[^1])["failed"]!.GetValue<string>();
        Assert.Contains(Kinds.Refused, failed);
        Assert.Equal($"Helper {nested}\n{failed}", (await again.Input(helper, 2, child)).Text);
    }

    [Theory, ClassData(typeof(Both))]
    public async Task Restart_recovers_the_parent_act_on_either_side_of_the_childs_close(bool closed)
    {
        await using var rig = await Rig.Open(Settings, null, parent, child);
        var (id, helper) = await StartHelper(rig, running: true);
        var receipt = Assert.Single(parent.Results);
        Assert.StartsWith($"Helper {helper} requested.", receipt);
        Assert.Contains("automatically", receipt);
        Assert.Single(parent.Turns);
        if (closed)
        {
            rig.Store.Wrote = m => { if (Rig.Written(Closed, helper)(m)) _ = rig.DropRuntime(); };
            Finish(child);
            await rig.Until(Rig.Written(Closed, helper));
        }
        await using var again = await rig.Restart();
        if (!closed)
        {
            Assert.Equal(Entry.Continue, (await again.Input(helper, 2, child)).Kind);
            child.Current.Report(new Report.ActProposed(new(2, 2, "finish"), ActClass.Door, Session.HandBack, "reviewed"));
        }
        var ran = await again.Ran(id, 2);
        var facts = await again.Until(m => m.Seq == ran.Seq);
        Assert.DoesNotContain(facts, Rig.Written(ActCutOff, id).Invoke);
        Assert.Equal($"Helper {helper}\nreviewed", parent.Turns.Last().Input.Text);
        Assert.Single(parent.Turns, turn => turn.Input.Kind == Entry.Answer);
        Assert.Equal(closed ? 1 : 2, child.Starts.Count);
    }
}
