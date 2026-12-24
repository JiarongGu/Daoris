using System.Text;
using System.Text.Json.Nodes;
using Daoris.Hal;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;
using static Daoris.Configuration.ConfigurationService;

namespace Daoris.Configuration.Tests;

public sealed class AskTests
{
    const string Machine = $"{Scope.Folder}/machine.json";

    // Leave room for the renewal tests to advance past the fake platform's hour-long lease.
    const string Asking = """{ "version": 1, "roles": { "builder": {} }, "doors": { "k": { "kind": "act.k@1", "is": "mcp" } }, "defaults": { "askSeconds": 86400, "doors": { "k": "ask" } } }""";

    static Message Act => new("act.k@1", "work");

    static async Task<Rig> Running((string Name, string Text)[]? files = null, bool window = true, TimeSpan? lease = null) =>
        await Rig.Open(await Rig.Holding([(Machine, Encoding.UTF8.GetBytes(Asking)), .. (files ?? []).Select(f => (f.Name, Encoding.UTF8.GetBytes(f.Text)))]), window, lease);

    /// <summary>A builder's session at workspace `w` and repository `r`, its consumer attached.</summary>
    static async Task<Handle> Session(Rig rig) =>
        rig.Kernel.Attach(JsonNode.Parse((await rig.Served(Prepare, "session=s attempt=1 role=builder workspace=w repository=r")).Body)!["consumer"]!.GetValue<long>());

    [Fact]
    public async Task A_hand_back_ask_names_the_files_alongside_the_exact_words()
    {
        var settings = Asking.Replace("\"k\": \"ask\"", "\"hand_back\": \"ask\"");
        await using var rig = await Rig.Open(await Rig.Holding([(Machine, Encoding.UTF8.GetBytes(settings))]));
        await using var agent = await Session(rig);
        const string words = "A description\n[Files handed back]\n- not-a-file";
        await agent.SendAsync(new Message(Runtime.Protocol.RuntimeProtocol.HandBack, "s")
        {
            Body = words, Attrs = Attrs.None.With("files", Value.List("report/表.csv")),
        });
        var ask = await rig.Asked();
        var input = JsonNode.Parse(WindowCard.Read(ask.Message.Message).Input)!;
        Assert.Equal(words, input["result"]!.GetValue<string>());
        Assert.Equal("report/表.csv", input["files"]![0]!.GetValue<string>());
        await rig.Answer(ask, "once");
    }

    [Fact]
    public async Task Always_cannot_widen_the_declaration_while_the_card_is_open()
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        await agent.SendAsync(Act);
        var first = await rig.Asked();
        await rig.Edit(Machine, Asking.Replace("act.k@1", "act.*"));
        Assert.Equal(Changed, (await rig.Told()).Kind);
        await rig.Answer(first, "always", "machine");
        var next = rig.Asked().AsTask();
        var released = agent.ReadAsync().WaitAsync(Patience.Token);
        Assert.Same(next, await Task.WhenAny(next, released).WaitAsync(Patience.Token));
        Assert.Null(await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / Scope.Machine.File(grants: true)));
        await rig.Answer(await next, "refuse");
        Assert.Equal(Kinds.Refused, (await released)!.Message.Message.Kind);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_gate_answer_commits_with_the_cards_grant_and_its_reload_result(bool held)
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        await agent.SendAsync(Act);
        var card = await rig.Asked();
        var answering = rig.Store.Committed(c => c.Closed.ContainsKey(card.Message.Message.Re!.Value));
        if (held) rig.Platform.FailNextRead("machine.json");
        await rig.Answer(card, "always", "machine");
        Assert.Equal(Kinds.Released, (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message.Kind);
        var reply = Assert.Single((await answering).Messages, m => m.Message.Kind == Grant && m.Message.Re == card.Message.Seq).Message;
        Assert.Null(reply.Key);
        Assert.Equal(Value.Of("machine"), reply.Attrs["grant"]);
        Assert.Equal(Value.Of(held ? "false" : "true"), reply.Attrs["inForce"]);
    }

    [Fact]
    public async Task A_throw_during_reload_records_once_and_the_grant_takes_effect_on_restart()
    {
        using var store = new Rig.Held();
        var files = await Rig.Holding((Machine, Encoding.UTF8.GetBytes(Asking)));
        WindowAsk card;
        await using (var rig = await Rig.Open(files, store: store))
        {
            await using var agent = await Session(rig);
            await agent.SendAsync(Act);
            card = await rig.Asked();
            var failed = store.Failing(Changed);
            await rig.Answer(card, "always", "machine");
            await failed;
            Assert.Equal(Kinds.Released, (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message.Kind);
        }
        await using var again = await Rig.Open(files, store: store);
        var profile = Given.FromBody((await again.Served(Explain, "role=builder")).Body);
        Assert.Equal(Cell.Allow, profile.Doors["k"].Cell);
        var record = again.Record();
        Assert.Equal(card.Message.Seq, Assert.Single(record, m => m.Message.Kind == Ask).Seq);
        var grant = Assert.Single(record, m => m.Message.Kind == Grant && m.Message.Re == card.Message.Seq);
        Assert.Equal(Value.Of("false"), grant.Message.Attrs["inForce"]);
        var answer = Assert.Single(record, m => m.Message.Kind == ConfigurationService.Answer && m.Message.Re == card.Message.Message.Re);
        Assert.Equal(Value.Of("once"), answer.Message.Attrs["answer"]);
        Assert.Contains("reload", answer.Message.Text);
    }

    [Fact]
    public async Task A_card_whose_first_write_rolled_back_still_reaches_the_window_once_for_the_same_take()
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        var failed = rig.Store.Failing(Ask);
        await agent.SendAsync(Act);
        await failed;
        await rig.Clock.UntilWaitingWithin(TimeSpan.FromSeconds(1), Patience.Token).WaitAsync(TimeSpan.FromSeconds(4));
        rig.Clock.Now += TimeSpan.FromSeconds(1);
        var card = await rig.Asked();
        await rig.Answer(card, "once");
        Assert.Equal(Kinds.Released, (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message.Kind);
        Assert.Single(rig.Record(), m => m.Message.Kind == Ask);
    }

    [Fact]
    public async Task A_failed_grant_commit_writes_neither_and_the_next_try_writes_both_for_the_same_press()
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        await agent.SendAsync(Act);
        var card = await rig.Asked();
        var failed = rig.Store.Failing(Grant);
        await rig.Answer(card, "always", "machine");
        await failed;
        var profile = Given.FromBody((await rig.Served(Explain, "role=builder")).Body);
        Assert.Equal(Cell.Allow, profile.Doors["k"].Cell);
        Assert.Null(rig.Store.Ending(card.Message.Message.Re!.Value));
        Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == Grant);
        var restart = Core.Open(State.From(rig.Store.Load()), Host.Wiring.Core.Charter, FakeClock.Lease, rig.Clock.Now);
        Assert.Equal(Kinds.Interrupted, restart.Closed[card.Message.Message.Re.Value].Word);
        Assert.Contains(restart.Messages, m => m.Message.Kind == Kinds.RequestClosed && m.Message.Re == card.Message.Message.Re
            && m.Message.Body == Kinds.Interrupted);
        Assert.Contains(restart.Messages, m => m.Message.Kind == Kinds.Refused && m.Message.Subject == Act.Subject);

        await rig.Clock.UntilWaitingWithin(TimeSpan.FromSeconds(1), Patience.Token);
        rig.Clock.Now += TimeSpan.FromSeconds(1);
        Assert.Equal(Kinds.Released, (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message.Kind);
        var grant = Assert.Single(rig.Record(), m => m.Message.Kind == Grant);
        Assert.Equal(card.Message.Seq, grant.Message.Re);
        Assert.Single(rig.Record(), m => m.Message.Kind == Ask);
    }

    // The person answers once, whichever fails first: a renewal of either take while they think, or the write that carries their answer to the act.
    [Theory]
    [InlineData(Asks, false)]
    [InlineData(WindowAsks.Group, false)]
    [InlineData(Asks, true)]
    public async Task One_write_that_fails_costs_neither_the_card_nor_its_answer(string group, bool answering)
    {
        var lease = group == Asks ? FakeClock.Lease : WindowLease;
        await using var rig = await Running(lease: group == Asks ? Core.AskWait * 3 : lease);
        await using var agent = await Session(rig);
        await agent.SendAsync(Act);
        var card = await rig.Asked();
        async Task TriedAgain()
        {
            await rig.Clock.UntilWaitingWithin(TimeSpan.FromSeconds(1), Patience.Token);
            rig.Clock.Now = rig.Clock.NextDue!.Value;
        }
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (answering)
            rig.Store.RefuseOnce(c => c.Messages.Any(m => m.Message.Kind == ConfigurationService.Answer && m.From == rig.Config.Consumer)
                && failed.TrySetResult());
        else
        {
            var half = rig.Clock.Now + lease / 2;
            await rig.Clock.UntilWaiting(half, Patience.Token);
            // A renewal writes nothing itself. It fails with the batch it is in, so the kernel is held in one commit while it and a write that fails come.
            Task<Sent>? shared = null;
            rig.Store.RefuseOnce(c => c.Messages.Any(m => m.Message.Subject == "fails"));
            var held = rig.Store.Committed(c => c.Messages.Any(m => m.Message.Subject == "holds"), _ =>
            {
                rig.Clock.Now = half;
                shared = rig.Window.SendAsync(new Message("tick", "fails"));
            });
            await rig.Window.SendAsync(new Message("tick", "holds")).WaitAsync(Patience.Token);
            await held;
            await Assert.ThrowsAsync<IOException>(() => shared!.WaitAsync(Patience.Token));
            await TriedAgain();
            // Past the lease of the take as it stood: only a renewal that was tried again still holds it.
            await rig.Clock.UntilWaiting(rig.Clock.Now + lease / 2, Patience.Token);
            rig.Clock.Now = half + lease / 2;
            await rig.Served(Explain, "role=builder");
            Assert.False(card.Closed.IsCompleted);
        }

        var pressed = rig.Answer(card, "once");
        if (answering)
        {
            await failed.Task.WaitAsync(Patience.Token);
            await TriedAgain();
        }
        Assert.Equal(Verdict.Admitted, (await pressed).Verdict);
        Assert.Equal(Kinds.Released, (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message.Kind);
        Assert.Single(rig.Record(), m => m.Message.Kind == Ask);
    }

    [Fact]
    public async Task A_refused_unit_sends_the_grant_alone_once_then_answers_the_gate()
    {
        var expires = new FakeClock().Now + FakeClock.Retry;
        var deny = new Condition(0, Effect.Deny, new(Grant, [])) { Expires = expires };
        var charter = Host.Wiring.Core.Charter with { Rules = Host.Wiring.Core.Charter.Rules.Add(deny) };
        await using var rig = await Rig.Open(await Rig.Holding((Machine, Encoding.UTF8.GetBytes(Asking))), charter: charter);
        await using var agent = await Session(rig);
        await agent.SendAsync(Act);
        var card = await rig.Asked();
        var gate = card.Message.Message.Re!.Value;
        var denied = rig.Store.Committed(c => c.Messages.Any(m => m.Message.Kind == Grant), _ => rig.Clock.Now = expires);
        await rig.Answer(card, "always", "machine");
        await denied;
        Assert.Equal(Kinds.Released, (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message.Kind);
        var answer = rig.Store.Ending(gate)!.Reply!;
        var grant = Assert.Single(rig.Store.Broadcasts(0, long.MaxValue), row => row.Kind == Grant);
        Assert.True(grant.Seq < answer.Seq);
        Assert.Equal(card.Message.Seq, rig.Store.Get(grant.Seq)!.Message.Re);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"version":1,"roles":{"\uD800":{}}}""")]
    [InlineData(null)]
    public async Task A_later_grant_preserves_a_file_the_last_reload_could_not_read(string? malformed)
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        await agent.SendAsync(Act);
        var card = await rig.Asked();
        var path = Scope.Machine.File(true);
        var previous = malformed ?? """{"version":1,"roles":{"builder":{"doors":{"other":{"kind":"act.*","is":"mcp"}}}}}""";
        if (malformed is null) rig.Platform.FailNextRead(path);
        await rig.Edit(path, previous);
        Assert.Equal(Rejected, (await rig.Told()).Kind);
        await rig.Answer(card, "always", "machine");
        Assert.Equal(Kinds.Released, (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message.Kind);
        var bytes = await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / path);
        if (malformed is not null)
        {
            Assert.Equal(previous, Encoding.UTF8.GetString(bytes!));
            Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == Grant);
            return;
        }
        var expected = JsonNode.Parse(previous)!;
        expected["roles"]!["builder"]!["doors"]!["k"] = JsonNode.Parse("""{"kind":"act.k@1","is":"mcp"}""");
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(bytes!)));
    }

    [Fact]
    public async Task An_equivalent_glob_edit_explains_the_previous_grant_on_the_new_card()
    {
        await using var rig = await Rig.Open(await Rig.Holding((Machine, Encoding.UTF8.GetBytes(Asking.Replace(Act.Kind, "act.*")))));
        await using var agent = await Session(rig);
        await agent.SendAsync(Act);
        await rig.Answer(await rig.Asked(), "always", "machine");
        await agent.ReadAsync().WaitAsync(Patience.Token);
        await rig.Edit(Machine, Asking.Replace(Act.Kind, "act.**"));
        await rig.Told();
        await rig.Told();
        Assert.Equal(Verdict.Held, (await agent.SendAsync(Act)).Verdict);
        var body = JsonNode.Parse((await rig.Asked()).Message.Message.Body)!;
        Assert.Equal("act.**", body["declarations"]?["k"]?["kind"]?.ToString());
        Assert.Equal("act.*", body["earlier"]?["k"]?["kind"]?.ToString());
    }

    [Theory]
    [InlineData("machine", "act.*", "mcp")]
    [InlineData("workspaces/other", "act.k@1", "tool")]
    public async Task A_machine_grant_applies_only_to_the_approved_declaration(string scope, string kind, string type)
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        await agent.SendAsync(Act);
        await rig.Answer(await rig.Asked(), "always", "machine");
        Assert.Equal(Changed, (await rig.Told()).Kind);
        await rig.Edit($"settings/{scope}.json", scope == "machine" ? Asking.Replace(Act.Kind, kind)
            : $$"""{"version":1,"doors":{"k":{"kind":"{{kind}}","is":"{{type}}"} } }""");
        Assert.Equal(Changed, (await rig.Told()).Kind);
        var profile = Given.FromBody((await rig.Served(Explain, "role=builder workspace=other")).Body);
        Assert.Equal(Cell.Ask, profile.Doors["k"].Cell);
    }

    [Fact]
    public async Task Concurrent_asks_keep_their_own_receipts_and_only_the_version_shown_can_answer()
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        var first = await agent.SendAsync(Act);
        var one = await rig.Asked();
        var second = await agent.SendAsync(Act);
        var two = await rig.Asked();

        Assert.Equal(Verdict.Denied, (await rig.Answer(one with { Version = two.Version }, "once")).Verdict);
        await rig.Answer(two, "refuse", text: "only the first");
        var refused = (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message;
        await rig.Answer(one, "once");
        var released = (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message;
        Assert.Equal((Kinds.Refused, (long?)second.Seq), (refused.Kind, refused.Re));
        Assert.Equal((Kinds.Released, (long?)first.Seq), (released.Kind, released.Re));
    }

    [Fact]
    public async Task A_roles_answer_time_overrides_defaults_and_changes_with_its_rules()
    {
        const string file = "settings/workspaces/w.json";
        const string text = """{"version":1,"defaults":{"askSeconds":90},"roles":{"builder":{"askSeconds":420}}}""";
        await using var rig = await Running([(file, text)]);
        await using var agent = await Session(rig);
        foreach (var seconds in new[] { 420, 90 })
        {
            if (seconds == 90)
            {
                await rig.Edit(file, """{"version":1,"defaults":{"askSeconds":90}}""");
                Assert.Equal(Changed, (await rig.Told()).Kind);
            }
            await agent.SendAsync(Act);
            var card = await rig.Asked();
            Assert.Equal(rig.Clock.Now.AddSeconds(seconds), card.Message.Message.Deadline);
            await rig.Answer(card, "refuse");
        }
    }

    [Theory]
    [InlineData("always", null)]
    [InlineData("always", "rooms/elsewhere")]
    [InlineData("other", null)]
    [InlineData("once", "machine")]
    public async Task An_unoffered_answer_leaves_the_ask_open(string answer, string? scope)
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        await agent.SendAsync(Act);
        var ask = await rig.Asked();

        Assert.Equal(Verdict.Denied, (await rig.Answer(ask, answer, scope)).Verdict);
        Assert.Equal(Verdict.Admitted, (await rig.Answer(ask, "refuse")).Verdict);
    }

    [Fact]
    public async Task A_replayed_ask_is_evidence_only_and_a_second_answer_is_refused()
    {
        await using var rig = await Running(window: false);
        var reader = await WindowAsks.OpenAsync(rig.Window, PressSeat.Desktop, FakeClock.Lease, rig.Clock);
        await rig.Runtime.DeclareAndJoinAsync("sent", [Ask], fromStart: false);
        await using var agent = await Session(rig);
        await agent.SendAsync(Act);
        await rig.Told();   // The ask is in the record before the window starts replay.
        await rig.Window.DeclareAndJoinAsync("history", [Ask], fromStart: true);
        var replayed = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.ReadWindow(reader, row => replayed.TrySetResult(row.Message.Seq));
        var ask = await rig.Asked();
        Assert.Equal(ask.Message.Seq, await replayed.Task.WaitAsync(Patience.Token));
        await agent.SendAsync(Act);
        var next = await rig.Asked();
        Assert.True(next.Message.Seq > ask.Message.Seq);
        Assert.Equal(Verdict.Admitted, (await rig.Answer(ask, "once")).Verdict);
        Assert.Equal(Verdict.Denied, (await rig.Answer(ask, "once")).Verdict);
        Assert.Equal(Verdict.Admitted, (await rig.Answer(next, "refuse")).Verdict);
    }

    // Cross the window lease before configuration's first renewal. Only the window waits at these half leases.
    static readonly TimeSpan WindowLease = FakeClock.Lease / 4;

    [Theory]
    [InlineData(Asks)]
    [InlineData(WindowAsks.Group)]
    public async Task The_first_renewal_counts_time_spent_committing_the_take(string group)
    {
        var lease = group == Asks ? FakeClock.Lease : WindowLease;
        await using var rig = await Running(lease: lease);
        await using var agent = await Session(rig);
        var half = rig.Clock.Now + lease / 2;
        var taken = rig.Store.Committed(c => c.Taken.Any(t => t.Group == group), _ => rig.Clock.Now = half - FakeClock.Retry);
        await agent.SendAsync(Act).WaitAsync(Patience.Token);
        await taken;
        await rig.Asked();
        await rig.Clock.UntilWaiting(half, Patience.Token);
        Assert.Equal(half, rig.Clock.NextDue);
    }

    static async Task PastLease(Rig rig, WindowAsk ask)
    {
        var half = WindowLease / 2;
        for (var i = 0; i < 3; i++)
        {
            await rig.Clock.UntilWaiting(rig.Clock.Now + half, Patience.Token);
            rig.Clock.Now += half;
            await rig.Served(Explain, "role=builder");
        }
        Assert.False(ask.Closed.IsCompleted);
        Assert.Null(rig.Store.Ending(ask.Message.Seq));
    }

    [Theory]
    [InlineData("the window is quitting")]
    [InlineData("the window is restarting")]
    public async Task Closing_refuses_presses_with_the_cause_but_holds_the_ask_until_the_runtime_has_closed(string reason)
    {
        await using var rig = await Running(lease: WindowLease);
        await using var agent = await Session(rig);
        await agent.SendAsync(Act);
        var ask = await rig.Asked();
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var closing = rig.CloseWindow(closed.Task, reason);
        try
        {
            await rig.Served(Explain, "role=builder");
            Assert.Null(rig.Store.Ending(ask.Message.Seq));
            var refused = await rig.Answer(ask, "once");
            Assert.Equal(Verdict.Denied, refused.Verdict);
            Assert.Equal(reason, refused.Reason);
            await PastLease(rig, ask);
        }
        finally
        {
            closed.TrySetResult();
            await closing.WaitAsync(Patience.Token);
        }
        await ask.Closed.WaitAsync(Patience.Token);
    }

    [Theory]
    [InlineData("once", null, null, Kinds.Released, nameof(Verdict.Held), false)]
    [InlineData("refuse", null, "not now", Kinds.Refused, nameof(Verdict.Held), false)]
    [InlineData("always", "workspaces/w", null, Kinds.Released, nameof(Verdict.Admitted), false)]
    [InlineData("always", "machine", null, Kinds.Released, nameof(Verdict.Held), true)]
    public async Task A_full_sessions_ask_reaches_the_window_with_its_act_door_and_scopes_a_prepare_is_served_meanwhile_once_allows_the_act_no_refuses_it_and_always_grants_its_door_at_the_scope_chosen_unless_an_edit_since_overrode_it(
        string answer, string? scope, string? said, string told, string next, bool edited)
    {
        await using var rig = await Running(lease: WindowLease);
        await using var agent = await Session(rig);
        var sent = await agent.SendAsync(Act);
        var asked = await rig.Asked();
        var body = JsonNode.Parse(asked.Message.Message.Body)!;
        Assert.Equal("s", body["session"]?.GetValue<string>());
        Assert.Equal((Verdict.Held, Ask, (long?)sent.Seq), (sent.Verdict, asked.Message.Message.Kind, rig.Record().Single(m => m.Seq == asked.Message.Message.Re).Message.Re));
        Assert.Equal("act.k@1 work k machine workspaces/w repositories/r", string.Join(" ", new[] { body["kind"]!, body["subject"]!, body["doors"]!.AsArray().Single()! }
            .Select(n => n.GetValue<string>()).Concat(body["always"]!.AsArray().Select(s => s!.GetValue<string>()))));
        Assert.True(body["once"]!.GetValue<bool>() && body["refuse"]!.GetValue<bool>());
        Assert.Equal(Prepared, (await rig.Served(Prepare, "session=t attempt=1 role=builder workspace=w")).Kind);   // while the person thinks
        await PastLease(rig, asked);
        if (edited)   // a narrower cell, set after a machine grant would be
        {
            await rig.Edit($"{Scope.Folder}/workspaces/w.json", """{ "version": 1, "roles": { "builder": { "doors": { "k": "ask" } } } }""");
            Assert.Equal(Changed, (await rig.Told()).Kind);
        }

        var sentAnswer = await rig.Answer(asked, answer, scope, said);
        var reply = rig.Store.Get(sentAnswer.Seq)!.Message;
        Assert.Equal((ConfigurationService.Answer, (long?)asked.Message.Seq, answer, scope, said),
            (reply.Kind, reply.Re, (reply.Attrs["answer"] as Value.Text)?.V, (reply.Attrs["scope"] as Value.Text)?.V, reply.Text));
        await asked.Closed.WaitAsync(Patience.Token);

        var notice = (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message;
        var ask = asked.Message.Message.Re;
        Assert.Equal((told, (long?)sent.Seq), (notice.Kind, notice.Re));
        var text = Assert.Single(rig.Record(), m => m.Message.Kind == ConfigurationService.Answer && m.Message.Re == ask).Message.Text;
        Assert.True(edited ? text?.StartsWith(Plans.Overridden) == true : text == said, text);
        var written = new List<string>();
        foreach (var name in new[] { "machine", "workspaces/w", "repositories/r" })
            if (await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / $"{Scope.Folder}/{name}.grants.json") is { } bytes)
            {
                written.Add(name);
                var file = SettingsFile.Read(Host.Wiring.Core, bytes, Scope.Of($"{Scope.Folder}/{name}.grants.json")!.Value.Scope, grants: true);
                var setting = file.Roles["builder"].Doors["k"];
                Assert.Equal(new DoorSetting(Cell.Allow, new(Act.Kind, DoorIs.Mcp)), setting);
                var changed = JsonNode.Parse((await rig.Told()).Body)!;
                Assert.True(JsonNode.DeepEquals(JsonNode.Parse($$"""{ "is": "grant", "ask": {{ask}} }"""), changed["cause"]), changed.ToJsonString());
                Assert.Equal(Encoding.UTF8.GetString(bytes), changed["changed"]![$"{Scope.Folder}/{name}.grants.json"]!.GetValue<string>());
            }
        Assert.Equal(edited ? "" : scope ?? "", string.Join(" ", written));
        Assert.Equal(1, rig.Sets());   // the session's profile's: the kernel holds no rule of the answer's
        Assert.Equal(next, (await agent.SendAsync(Act)).Verdict.ToString());
    }

    [Theory]
    [InlineData(false, Kinds.Refused)]
    [InlineData(true, Kinds.Released)]
    public async Task An_ask_no_window_reads_is_refused_at_once_and_one_whose_window_went_holding_it_is_put_to_the_window_again(bool window, string told)
    {
        await using var rig = await Running(window: window);
        await using var agent = await Session(rig);
        var sent = await agent.SendAsync(Act);
        if (window)
        {
            var first = await rig.Asked();
            await rig.WindowComesBack();   // its take of the ask went with it: the window's request ends interrupted
            var again = await rig.Asked();
            Assert.Equal(first.Message.Message.Re, again.Message.Message.Re);
            await rig.Answer(again, "once");
        }

        var notice = (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message;
        Assert.Equal((told, (long?)sent.Seq), (notice.Kind, notice.Re));
        if (window) return;
        var answer = Assert.Single(rig.Record(), m => m.Message.Kind == ConfigurationService.Answer);   // the chain: the act, its ask, configuration's answer
        Assert.Equal(((long?)rig.Config.Consumer, "refuse", (long?)sent.Seq),
            (answer.From, (answer.Message.Attrs["answer"] as Value.Text)?.V, rig.Record().Single(m => m.Seq == answer.Message.Re).Message.Re));
        Assert.StartsWith(Plans.NoWindow, answer.Message.Text);
    }

    [Fact]
    public async Task A_providers_own_class_is_explained_after_a_grant_without_being_offered_to_the_run()
    {
        const string own = """{ "version": 1, "doors": { "run": { "kind": "act.own.run@1", "is": "own" } }, "defaults": { "doors": { "run": "ask" } } }""";
        await using var rig = await Running([(Scope.Workspace("w").File(false), own)]);
        const string session = "session=s attempt=1 role=builder workspace=w";
        var given = Given.FromBody((await rig.Served(Prepare, session)).Body);
        await using var agent = rig.Kernel.Attach(given.Consumer!.Value);
        var act = new Message("act.own.run@1", "work");

        Assert.Equal(Verdict.Held, (await agent.SendAsync(act)).Verdict);
        await rig.Answer(await rig.Asked(), "always", "workspaces/w");

        Assert.Equal(Kinds.Released, (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message.Kind);
        Assert.Equal(Verdict.Admitted, (await agent.SendAsync(act)).Verdict);
        Assert.Equal(["ask", "board", "hand_back", "hand_over", "helper.start", "k", "learn", "read_source", "reassign", "record", "redirect", "split", "status", "stop", "wait"], given.Doors.Keys);
        Assert.Equal(given.Doors.Keys, Given.FromBody((await rig.Served(Prepare, session)).Body).Doors.Keys);
        var explained = Given.FromBody((await rig.Served(Explain, "role=builder workspace=w")).Body);
        Assert.Equal(new Door(act.Kind, DoorIs.Own, Cell.Allow), explained.Doors["run"]);
    }

    [Fact]
    public async Task Withdrawal_before_configuration_carries_always_releases_the_gate_take_without_a_grant()
    {
        await using var rig = await Running(window: false);
        await WindowAsks.OpenAsync(rig.Window, PressSeat.Desktop, FakeClock.Lease, rig.Clock);
        await using var agent = await Session(rig);
        var sent = await agent.SendAsync(Act);
        var card = (await rig.Window.ReadAsync().WaitAsync(Patience.Token))!;
        var gate = card.Message.Message.Re!.Value;
        var released = rig.Store.Committed(c => c.Untaken.Any(t => t.Seq == gate));

        // Commit in order before the cancellation callback can withdraw the window request.
        using var unit = agent.BeginUnit();
        unit.Send(new Message(Kinds.Withdraw, "work") { Body = $$"""{"seq":{{sent.Seq}}}""" });
        unit.Acknowledge(card.Receipt, new Message(ConfigurationService.Answer, Services.Window)
        {
            Attrs = Attrs.None.With("answer", "always").With("scope", "machine"),
        }, rig.Window);
        Assert.All(await unit.CommitAsync().WaitAsync(Patience.Token), result => Assert.Equal(Verdict.Admitted, result.Verdict));
        await released;
        await rig.Served(Explain, "role=builder");
        Assert.DoesNotContain(rig.Store.Load().Takes, t => t.Seq == gate);
        Assert.Null(await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / Scope.Machine.File(grants: true)));
        Assert.DoesNotContain((await released).Messages, m => m.Message.Re == gate);
        Assert.Equal(Verdict.Held, (await agent.SendAsync(Act)).Verdict);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Withdrawal_during_or_after_reload_keeps_the_record_of_the_grant(bool during)
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        var sent = await agent.SendAsync(Act);
        var card = await rig.Asked();
        var gate = card.Message.Message.Re!.Value;
        // Withdraw at the profile switch so the ask has ended by the time reload reports the change.
        Task<Sent>? withdrawal = null;
        // An explain can finish before the editor records the grant and acknowledges the ask.
        var answered = rig.Store.Committed(c =>
        {
            if (during ? c.Consumers.Any(a => a.Id == agent.Consumer) : c.Closed.ContainsKey(gate))
                withdrawal ??= agent.SendAsync(new Message(Kinds.Withdraw, "work") { Body = $$"""{"seq":{{sent.Seq}}}""" });
            return c.Untaken.Any(t => t.Seq == gate);
        });
        await rig.Answer(card, "always", "machine");
        await answered;
        Assert.Equal(during ? Verdict.Admitted : Verdict.Denied, (await withdrawal!.WaitAsync(Patience.Token)).Verdict);
        var record = rig.Record();
        var grant = Assert.Single(record, m => m.Message.Kind == Grant && m.Message.Re == card.Message.Seq);
        var ack = Assert.Single(record, m => m.Message.Kind == ConfigurationService.Answer && m.Message.Re == gate);
        Assert.True(grant.Seq < ack.Seq);
        Assert.DoesNotContain(rig.Store.Load().Takes, t => t.Seq == gate);
        Assert.Equal(Value.Of("true"), grant.Message.Attrs["inForce"]);
        Assert.Equal(Verdict.Admitted, (await agent.SendAsync(Act)).Verdict);
    }

    [Fact]
    public async Task An_act_withdrawn_while_the_window_holds_its_ask_withdraws_the_windows_ask()
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        var sent = await agent.SendAsync(Act);
        var asked = await rig.Asked();
        await agent.SendAdmittedAsync(new Message(Kinds.Withdraw, "work") { Body = $$"""{"seq":{{sent.Seq}}}""" });   // the kernel's ask ends with its act

        await asked.Closed.WaitAsync(Patience.Token);
        Assert.DoesNotContain(rig.Store.Load().Takes, t => t.Seq == asked.Message.Seq);
        Assert.Equal(Verdict.Denied, (await rig.Answer(asked, "once")).Verdict);
        Assert.DoesNotContain(rig.Record(), m => m.Message.Re == asked.Message.Seq && m.Message.Kind == ConfigurationService.Answer);
    }

    [Fact]
    public async Task An_ask_the_window_does_not_answer_by_its_deadline_times_out_its_take_renewed_until_then_and_the_windows_ask_withdrawn()
    {
        // Leave the clock's half-lease waits to configuration alone in this test.
        await using var rig = await Running(lease: Core.AskWait * 3);
        await using var agent = await Session(rig);
        var sent = await agent.SendAsync(Act);
        var asked = await rig.Asked();
        var deadline = asked.Message.Message.Deadline!.Value;   // the kernel's ask's

        for (var at = rig.Clock.Now; at < deadline;)   // past the lease: configuration renews its take each half of it, up to the deadline
        {
            at = at + FakeClock.Lease / 2 < deadline ? at + FakeClock.Lease / 2 : deadline;
            await rig.Clock.UntilWaiting(at, Patience.Token);
            await rig.Served(Explain, "role=builder");   // behind the renewal before it, which the kernel has then carried out
            rig.Clock.Now = at;
        }

        var told = (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message;
        Assert.Equal((Kinds.TimedOut, (long?)sent.Seq), (told.Kind, told.Re));
        await asked.Closed.WaitAsync(Patience.Token);
    }
}
