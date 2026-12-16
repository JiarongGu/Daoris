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
    const string Asking = """{ "version": 1, "doors": { "k": { "kind": "act.k@1", "is": "mcp" } }, "defaults": { "askSeconds": 86400, "doors": { "k": "ask" } } }""";

    static Message Act => new("act.k@1", "work");

    static async Task<Rig> Running((string Name, string Text)[]? files = null, bool window = true, TimeSpan? lease = null) =>
        await Rig.Open(await Rig.Holding([(Machine, Encoding.UTF8.GetBytes(Asking)), .. (files ?? []).Select(f => (f.Name, Encoding.UTF8.GetBytes(f.Text)))]), window, lease);

    /// <summary>A builder's session at workspace `w` and repository `r`, its consumer attached.</summary>
    static async Task<Handle> Session(Rig rig) =>
        rig.Kernel.Attach(JsonNode.Parse((await rig.Served(Prepare, "session=s attempt=1 role=builder workspace=w repository=r")).Body)!["consumer"]!.GetValue<long>());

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
    public async Task The_card_has_its_own_record_of_the_grant_scope_and_whether_it_took_effect(bool held)
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        await agent.SendAsync(Act);
        var card = await rig.Asked();
        if (held) rig.Platform.FailNextRead("machine.json");
        await rig.Answer(card, "always", "machine");
        Assert.Equal(Kinds.Released, (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message.Kind);
        await rig.Store.Published(card.Message.Seq);
        var reply = Assert.Single(rig.Record(), m => m.Message.Kind == Grant && m.Message.Re == card.Message.Seq).Message;
        Assert.Equal(Value.Of("machine"), reply.Attrs["grant"]);
        Assert.Equal(Value.Of(held ? "false" : "true"), reply.Attrs["inForce"]);
    }

    [Fact]
    public async Task The_gate_is_answered_before_a_grant_retry_at_the_end_of_its_lease()
    {
        var lease = TimeSpan.FromSeconds(30);
        var backoff = TimeSpan.FromSeconds(16);
        await using var rig = await Rig.Open(await Rig.Holding((Machine, Encoding.UTF8.GetBytes(Asking))), configLease: lease, backoff: backoff);
        await using var agent = await Session(rig);
        var act = await agent.SendAsync(Act);
        var card = await rig.Asked();
        rig.Clock.Now += lease - backoff;
        var failed = rig.Store.Failing(Grant);
        await rig.Answer(card, "always", "machine");
        try
        {
            await failed;
            await rig.Clock.UntilWaiting(rig.Clock.Now + backoff, Patience.Token);
            Assert.NotNull(rig.Store.Ending(card.Message.Message.Re!.Value));
            var notice = (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message;
            Assert.Equal((Kinds.Released, (long?)act.Seq), (notice.Kind, notice.Re));
        }
        finally { rig.Clock.Now += backoff; }
        await rig.Store.Published(card.Message.Seq);
    }

    [Fact]
    public async Task A_pending_outbox_write_leaves_the_next_gate_answer_free()
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        await agent.SendAsync(Act);
        var first = await rig.Asked();
        var second = await agent.SendAsync(Act);
        var next = await rig.Asked();
        var writing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Platform.BeforeWrite = path => path.Name == "grant-outbox.json" && writing.TrySetResult()
            ? resume.Task.WaitAsync(Patience.Token) : Task.CompletedTask;
        try
        {
            await rig.Answer(first, "always", "machine");
            await writing.Task.WaitAsync(Patience.Token);
            await rig.Answer(next, "refuse");
            await agent.ReadAsync().WaitAsync(Patience.Token);
            var refused = (await agent.ReadAsync().WaitAsync(TimeSpan.FromSeconds(5)))!.Message.Message;
            Assert.Equal((Kinds.Refused, (long?)second.Seq), (refused.Kind, refused.Re));
        }
        finally { resume.SetResult(); }
        await rig.Store.Published(first.Message.Seq);
    }

    [Fact]
    public async Task A_transient_grant_failure_cannot_use_up_the_shared_start_deadline()
    {
        using var store = new Rig.Held();
        using var starting = new CancellationTokenSource();
        var grants = SettingsFile.Granted(null, "builder", new Dictionary<string, Declaration> { ["k"] = new(Act.Kind, DoorIs.Mcp) },
            new(1, "work", "w", null, null));
        store.Refuse(c =>
        {
            if (!c.Messages.Any(m => m.Message.Kind == Grant)) return false;
            starting.Cancel();
            return true;
        });
        await using var rig = await Rig.Open(await Rig.Holding((Scope.Machine.File(true), Encoding.UTF8.GetBytes(grants))),
            store: store, starting: starting.Token);
        await rig.Clock.UntilWaiting(rig.Clock.Now + Rig.Backoff, Patience.Token);
        Assert.Equal(Explained, (await rig.Served(Explain, "role=builder")).Kind);
        rig.Clock.Now += Rig.Backoff;
        await store.Published(1);
    }

    [Fact]
    public async Task An_unreadable_outbox_cannot_stop_configuration_or_be_overwritten_by_another_grant()
    {
        var path = $"{Scope.Folder}/grant-outbox.json";
        await using var rig = await Running([(path, "{")]);
        await using var agent = await Session(rig).WaitAsync(TimeSpan.FromSeconds(5));
        await agent.SendAsync(Act);
        var card = await rig.Asked();
        await rig.Answer(card, "always", "machine");
        Assert.Equal(Kinds.Released, (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message.Kind);
        await rig.Store.Published(card.Message.Seq);
        Assert.Equal("{", Encoding.UTF8.GetString((await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / path))!));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task Replacing_the_grants_file_after_a_failed_publication_cannot_erase_the_card_on_restart(bool duringBackoff, bool reused)
    {
        using var store = new Rig.Held();
        var files = await Rig.Holding((Machine, Encoding.UTF8.GetBytes(Asking)));
        var path = Scope.Machine.File(true);
        long card;
        await using (var rig = await Rig.Open(files, store: store, backoff: duringBackoff ? Rig.Backoff : FakeClock.Lease))
        {
            await using var agent = await Session(rig);
            await agent.SendAsync(Act);
            var asked = await rig.Asked();
            card = asked.Message.Seq;
            var failed = store.Failing(Grant);
            await rig.Answer(asked, "always", "machine");
            await failed;
            if (duringBackoff) await rig.Clock.UntilWaiting(rig.Clock.Now + Rig.Backoff, Patience.Token);
            await agent.ReadAsync().WaitAsync(Patience.Token);
            var hash = Given.FromBody((await rig.Served(Explain, "role=builder")).Body).Files![path];
            var replacement = reused ? SettingsFile.Granted(null, "builder",
                new Dictionary<string, Declaration> { ["k"] = new("act.*", DoorIs.Mcp) }, new(card, "different", "w", null, null))
                : """{"version":1}""";
            Assert.Equal(Written, (await rig.Served(Write, $"scope=machine.grants replaces={hash}", replacement)).Kind);
            Assert.Equal(replacement, Encoding.UTF8.GetString((await files.ReadAsync(FilePath.Parse(Rig.Home) / path))!));
            Assert.Equal(Verdict.Held, (await agent.SendAsync(Act)).Verdict);
        }
        await using var again = await Rig.Open(files, store: store);
        await store.Published(card);
        var fact = Assert.Single(again.Record(), m => m.Message.Kind == Grant).Message;
        Assert.Equal((card, Act.Subject), (fact.Re, fact.Subject));
        Assert.Equal(Value.Of("false"), fact.Attrs["inForce"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_written_grant_recovers_its_card_once_after_a_failed_publication_or_a_restart(bool restart)
    {
        using var store = new Rig.Held();
        var files = await Rig.Holding((Machine, Encoding.UTF8.GetBytes(Asking)));
        long card;
        Message Evidence(Rig rig) => Assert.Single(rig.Record(), m => m.Message.Kind == Grant && m.Message.Re == card).Message;
        await using (var rig = await Rig.Open(files, store: store))
        {
            await using var agent = await Session(rig);
            await agent.SendAsync(Act);
            var asked = await rig.Asked();
            card = asked.Message.Seq;
            var writing = store.Hold(c => c.Messages.Any(m => m.Message.Kind == Changed));
            if (!restart) store.Refuse(c => c.Messages.Any(m => m.Message.Kind == Grant));
            try
            {
                await rig.Answer(asked, "always", "machine");
                await writing;
                if (restart) await rig.Config.DisposeAsync();
            }
            finally { store.Go(); }
            if (!restart)
            {
                // The publisher retries before the kernel's own failed-batch timer.
                using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var released = agent.ReadAsync(bound.Token);
                try { await rig.Clock.UntilWaiting(rig.Clock.Now + Rig.Backoff, bound.Token); }
                finally { rig.Clock.Now += bound.IsCancellationRequested ? FakeClock.Retry : Rig.Backoff; }
                Assert.Equal(Kinds.Released, (await released)!.Message.Message.Kind);
                await store.Published(card);
                Assert.Equal(card, Evidence(rig).Re);
            }
        }
        await using (var recovered = await Rig.Open(files, store: store))
        {
            await store.Published(card);
            var grant = Evidence(recovered);
            Assert.Equal(card, grant.Re);
            Assert.Equal(Value.Of("machine"), grant.Attrs["grant"]);
            Assert.Equal(Value.Of("true"), grant.Attrs["inForce"]);
        }
        // Remove the allow and follow the original card with a fresh one. Its commit proves the resend has finished.
        var path = FilePath.Parse(Rig.Home) / Scope.Machine.File(true);
        var original = SettingsFile.Read((await files.ReadAsync(path))!, Scope.Machine, true);
        var next = SettingsFile.Granted(original, "builder", new Dictionary<string, Declaration> { ["k"] = new("act.*", DoorIs.Mcp) },
            new(card + 1, "another", "w", null, null));
        await files.WriteWholeAsync(path, Encoding.UTF8.GetBytes(next));
        await using var again = await Rig.Open(files, store: store);
        await store.Published(card + 1);
        Assert.Equal(Value.Of("true"), Evidence(again).Attrs["inForce"]);
    }

    [Theory]
    [InlineData(Grant)]
    [InlineData(Changed)]
    public async Task Expired_publication_or_a_throwing_reload_finishes_the_ask_and_leaves_evidence_for_restart(string failed)
    {
        using var store = new Rig.Held();
        var files = await Rig.Holding((Machine, Encoding.UTF8.GetBytes(Asking)));
        long card;
        await using (var rig = await Rig.Open(files, store: store, backoff: FakeClock.Lease))
        {
            await using var agent = await Session(rig);
            await agent.SendAsync(Act);
            var asked = await rig.Asked();
            card = asked.Message.Seq;
            var failing = store.Failing(failed);
            await rig.Answer(asked, "always", "machine");
            await failing;
            Assert.Equal(Kinds.Released, (await agent.ReadAsync().WaitAsync(TimeSpan.FromSeconds(10)))!.Message.Message.Kind);
            Assert.Equal(Explained, (await rig.Served(Explain, "role=builder")).Kind);
            Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == Grant);
        }
        await using var again = await Rig.Open(files, store: store);
        await store.Published(card);
        Assert.Equal(card, Assert.Single(again.Record(), m => m.Message.Kind == Grant).Message.Re);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Recovery_checks_all_original_declarations_even_after_removal_or_replacement(bool replace)
    {
        var scope = Scope.Machine;
        var machine = """
            {"version":1, "doors":{"k":{"kind":"act.k@1","is":"mcp"}, "other":{"kind":"act.*","is":"own"}},
             "defaults":{"doors":{"k":"ask","other":"ask"}}}
            """;
        Dictionary<string, Declaration> doors = new() { ["k"] = new(Act.Kind, DoorIs.Mcp) };
        if (!replace) doors["other"] = new("act.*", DoorIs.Own);
        var grants = SettingsFile.Granted(null, "builder", doors, new(1, "first", "w", null, null));
        if (replace)
        {
            machine = machine.Replace(Act.Kind, "act.*");
            doors["k"] = new("act.*", DoorIs.Mcp);
            grants = SettingsFile.Granted(SettingsFile.Read(grants, scope, true), "builder", doors, new(2, "next", "w", null, null));
        }
        else
        {
            var edited = JsonNode.Parse(grants)!;
            Assert.True(edited["roles"]!["builder"]!["doors"]!.AsObject().Remove("other"));
            grants = edited.ToJsonString();
        }
        await using var rig = await Rig.Open(await Rig.Holding((Machine, Encoding.UTF8.GetBytes(machine)), (scope.File(true), Encoding.UTF8.GetBytes(grants))));
        await rig.Store.Published(1);
        Value? Applied(long card) => Assert.Single(rig.Record(), m => m.Message.Kind == Grant && m.Message.Re == card).Message.Attrs["inForce"];
        Assert.Equal(Value.Of("false"), Applied(1));
        if (replace)
        {
            await rig.Store.Published(2);
            Assert.Equal(Value.Of("true"), Applied(2));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_later_grant_preserves_a_file_the_last_reload_could_not_read(bool malformed)
    {
        await using var rig = await Running();
        await using var agent = await Session(rig);
        await agent.SendAsync(Act);
        var card = await rig.Asked();
        var path = Scope.Machine.File(true);
        var previous = malformed ? "{" : SettingsFile.Granted(null, "builder",
            new Dictionary<string, Declaration> { ["k"] = new("act.*", DoorIs.Mcp) }, new(1, "earlier", null, null, null));
        if (!malformed) rig.Platform.FailNextRead(path);
        await rig.Edit(path, previous);
        Assert.Equal(Rejected, (await rig.Told()).Kind);
        await rig.Answer(card, "always", "machine");
        Assert.Equal(Kinds.Released, (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message.Kind);
        var bytes = await rig.Files.ReadAsync(FilePath.Parse(Rig.Home) / path);
        if (malformed)
        {
            Assert.Equal(previous, Encoding.UTF8.GetString(bytes!));
            Assert.DoesNotContain(rig.Record(), m => m.Message.Kind == Grant);
            return;
        }
        var saved = SettingsFile.Read(bytes!, Scope.Machine, true);
        Assert.Equal([1L, card.Message.Seq], saved.Cards.Select(c => c.Source.Card));
    }

    [Fact]
    public async Task Recovery_continues_to_the_next_card_after_a_publication_expires()
    {
        using var store = new Rig.Held();
        byte[] Card(long id) => Encoding.UTF8.GetBytes(SettingsFile.Granted(null, "builder",
            new Dictionary<string, Declaration> { ["k"] = new(Act.Kind, DoorIs.Mcp) }, new(id, "work", "w", null, null)));
        store.Refuse(c => c.Messages.Any(m => m.Message.Kind == Grant && m.Message.Re == 1));
        var files = await Rig.Holding((Scope.Machine.File(true), Card(1)), (Scope.Workspace("w").File(true), Card(2)));
        await using var rig = await Rig.Open(files, store: store, backoff: FakeClock.Lease);
        await store.Published(2);
        Assert.Equal(2, Assert.Single(rig.Record(), m => m.Message.Kind == Grant).Message.Re);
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
        var reader = await WindowAsks.OpenAsync(rig.Window, FakeClock.Lease, rig.Clock);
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
        var committing = rig.Store.Hold(c => c.Taken.Any(t => t.Group == group));
        await agent.SendAsync(Act);
        await committing;
        rig.Clock.Now = half - FakeClock.Retry;
        rig.Store.Go();
        await rig.Asked();
        await rig.Served(Explain, "role=builder");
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
                var file = SettingsFile.Read(bytes, Scope.Of($"{Scope.Folder}/{name}.grants.json")!.Value.Scope, grants: true);
                var setting = file.Roles["builder"].Doors["k"];
                Assert.Equal((Cell.Allow, new Declaration(Act.Kind, DoorIs.Mcp), asked.Message.Seq),
                    (setting.Cell, setting.Approved, Assert.Single(file.Cards).Source.Card));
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
        Assert.Equal(["k"], given.Doors.Keys);
        Assert.Equal(given.Doors.Keys, Given.FromBody((await rig.Served(Prepare, session)).Body).Doors.Keys);
        var explained = Given.FromBody((await rig.Served(Explain, "role=builder workspace=w")).Body);
        Assert.Equal(new Door(act.Kind, DoorIs.Own, Cell.Allow), explained.Doors["run"]);
    }

    [Fact]
    public async Task Withdrawal_before_configuration_carries_always_releases_the_gate_take_without_a_grant()
    {
        await using var rig = await Running(window: false);
        await WindowAsks.OpenAsync(rig.Window, FakeClock.Lease, rig.Clock);
        await using var agent = await Session(rig);
        var sent = await agent.SendAsync(Act);
        var card = (await rig.Window.ReadAsync().WaitAsync(Patience.Token))!;
        var gate = card.Message.Message.Re!.Value;
        var released = rig.Store.Hold(c => c.Untaken.Any(t => t.Seq == gate));

        // Commit in order before the cancellation callback can withdraw the window request.
        using var unit = agent.BeginUnit();
        unit.Send(new Message(Kinds.Withdraw, "work") { Body = $$"""{"seq":{{sent.Seq}}}""" });
        unit.Acknowledge(card.Receipt, new Message(ConfigurationService.Answer, Services.Window)
        {
            Attrs = Attrs.None.With("answer", "always").With("scope", "machine"),
        }, rig.Window);
        try
        {
            Assert.All(await unit.CommitAsync().WaitAsync(Patience.Token), result => Assert.Equal(Verdict.Admitted, result.Verdict));
            await released;
        }
        finally { rig.Store.Go(); }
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
        var answered = rig.Store.Hold(c => during ? c.Messages.Any(m => m.Message.Kind == Changed) : c.Closed.ContainsKey(card.Message.Message.Re!.Value));
        Task<Sent> withdrawal;
        try
        {
            await rig.Answer(card, "always", "machine");
            await answered;
            withdrawal = agent.SendAsync(new Message(Kinds.Withdraw, "work") { Body = $$"""{"seq":{{sent.Seq}}}""" });
        }
        finally { rig.Store.Go(); }
        Assert.Equal(during ? Verdict.Admitted : Verdict.Denied, (await withdrawal.WaitAsync(Patience.Token)).Verdict);
        await rig.Served(Explain, "role=builder");
        await rig.Store.Published(card.Message.Seq);
        var grant = Assert.Single(rig.Record(), m => m.Message.Kind == Grant && m.Message.Re == card.Message.Seq);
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

        for (var at = rig.Clock.Now; at < deadline;)   // past the lease: configuration renews its take each half of it, and waits last for the deadline
        {
            at = at + FakeClock.Lease / 2 < deadline ? at + FakeClock.Lease / 2 : deadline;
            await rig.Clock.UntilWaiting(at, Patience.Token);   // set once the renewal before it was carried out
            rig.Clock.Now = at;
        }

        var told = (await agent.ReadAsync().WaitAsync(Patience.Token))!.Message.Message;
        Assert.Equal((Kinds.TimedOut, (long?)sent.Seq), (told.Kind, told.Re));
        await asked.Closed.WaitAsync(Patience.Token);
    }
}
