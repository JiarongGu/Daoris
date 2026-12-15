using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.SessionFact;

namespace Daoris.Views.Tests;

public sealed class SnapshotTests
{
    [Fact]
    public void Preview_follows_overlapping_rules_and_only_offers_questions_a_person_can_answer()
    {
        var given = Given.FromBody("""
            { "harness":"full", "profileHash":"p", "cast":{}, "env":{}, "origins":{}, "queues":{}, "doors":{
              "all":{"kind":"act.*","is":"own","cell":"ask"},
              "send":{"kind":"act.send@1","is":"tool","cell":"allow"},
              "stop":{"kind":"act.stop@1","is":"tool","cell":"ask"},
              "deny":{"kind":"act.st*","is":"own","cell":"refused"} } }
            """);
        var preview = RolePreview.From(given with { AskSeconds = 45 }, null);
        Assert.Equal(["send"], preview.Asking);
        var wire = JsonSerializer.SerializeToElement(preview, Messages.Json);
        Assert.Equal(45, wire.GetProperty("askSeconds").GetInt32());
        Assert.Equal(given.OnLimit.Length, wire.GetProperty("steps").GetArrayLength());
        Assert.Empty(RolePreview.From(given with { Harness = Harness.Restricted }, null).Asking);
    }

    [Fact]
    public void Home_names_the_latest_session_only_after_replay_and_supplies_its_own_empty_words()
    {
        using var store = new SqliteStore(":memory:");
        var views = new ViewService(store);
        views.Watch.CaughtUp(0);
        var empty = views.Open(new("home")).Rows.Single(r => r.Kind == "page");
        Assert.Equal("empty", empty.Detail?.Key);
        var start = new Requested("s", "builder", new(), "work", "build", null);
        views.Watch.Row(new(new(1, null, default, start.ToMessage()), 1, 0, 0, null, false, default, false));
        var home = views.Paint()!.Upsert.Single(r => r.Kind == "page");
        Assert.Null(home.Detail);
        Assert.Equal(["session/s"], home.Children);
    }

    [Fact]
    public async Task A_window_cannot_publish_runtime_facts_or_direct_wakes_or_configuration_cards_and_loads()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, new FakeClock(), Services.Charter, FakeClock.Retry, FakeClock.Lease);
        await using var window = kernel.Attach(kernel.Members[3]);
        foreach (var kind in SessionFact.Watched.Concat([RuntimeProtocol.Park, RuntimeProtocol.WorkReady, RuntimeProtocol.Reset,
                     ConfigurationService.Loaded, ConfigurationService.Ask]))
            Assert.Equal(Verdict.Denied, (await window.SendAsync(new(kind, "work")).WaitAsync(Patience.Token)).Verdict);
    }

    static Changes Cards(int count)
    {
        var batch = new Changes();
        batch.Consumers.Add(new(2, null, Attrs.None.With(Services.Attr, Services.Config), default));
        batch.Messages.Add(new(1, 7, default, new("publish", "work") { Body = "held" }));
        batch.Messages.Add(new(2, null, default, new(Kinds.Ask, "work") { Request = true, Re = 1 }));
        for (int i = 3; i < count + 3; ++i)
        {
            batch.Messages.Add(new(i, 2, default, new(ConfigurationService.Ask, "work") { Re = 2, Request = true,
                Body = """{"session":"s","kind":"publish","subject":"work","doors":["post"],"refuse":"no","always":{"machine":"yes"}}""" }));
            batch.Decisions.Add(new(i, default, "allowed", []));
            batch.Closed.Add(i, new(i, null, Kinds.Interrupted, null, null));
        }
        return batch;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Admissions_after_a_timer_or_hold_reach_the_watch_even_when_already_ended(bool timer)
    {
        using var store = new SqliteStore(":memory:");
        var clock = new FakeClock();
        var charter = Services.Charter;
        if (!timer) charter = charter with { Rules = charter.Rules.Add(new(0, Effect.Ask, new(ConfigurationService.Ask, []))) };
        await using var kernel = Microkernel.Open(store, clock, charter, FakeClock.Retry, FakeClock.Lease);
        await using var config = kernel.Attach(kernel.Members[1]);
        await using var window = kernel.Attach(kernel.Members[3]);
        var reader = await WindowAsks.OpenAsync(window, FakeClock.Lease, clock);
        var question = await Configuration.Tests.GateCard.Question(kernel, config, clock);
        var due = clock.Now + FakeClock.Lease / 4;
        var sent = await config.SendAsync(question with { Due = timer ? due : null });
        Assert.Equal(timer ? Verdict.Scheduled : Verdict.Held, sent.Verdict);
        if (timer) clock.Now = due;
        else
        {
            var take = await config.ReadAsync().WaitAsync(Patience.Token);
            await config.Acknowledge(take!.Receipt, new(ConfigurationService.Answer, "work") { Attrs = Attrs.None.With("answer", "once") });
        }
        clock.Now = question.Deadline!.Value;
        await config.SendAdmittedAsync(new("tick", "work"));
        Assert.Equal(Kinds.TimedOut, store.Ending(sent.Seq)?.Word);
        var views = new ViewService(store);
        var run = reader.RunAsync(_ => Assert.Fail(), _ => { }, views.Watch);
        await views.Ready.WaitAsync(Patience.Token);
        await reader.CloseAsync(Task.CompletedTask);
        await run.WaitAsync(Patience.Token);
        Assert.Equal(sent.Seq, Assert.Single(views.Permissions.Read([]).Receipts).Card.Seq);
    }

    [Fact]
    public async Task A_paused_card_decoder_blocks_neither_record_writes_nor_permission_reads()
    {
        using var store = new SqliteStore(":memory:");
        var batch = Cards(1);
        store.Commit(batch);
        using var resume = new ManualResetEventSlim();
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var views = new ViewService(store, message =>
        {
            reading.SetResult();
            resume.Wait(Patience.Token);
            return WindowCard.Read(message);
        });
        var row = Task.Run(() => views.Watch.Row(new(batch.Messages.Last(), 1, 0, 0, null, false, default, false)));
        try
        {
            await reading.Task.WaitAsync(Patience.Token);
            await Task.Run(() => store.Commit(new Changes { Messages = { new(4, 7, default, new("work", "next")) } })).WaitAsync(Patience.Token);
            Assert.Empty(views.Permissions.Read([]).Receipts);
        }
        finally { resume.Set(); await row.WaitAsync(Patience.Token); }
        Assert.Single(views.Permissions.Read([]).Receipts);
    }

    [Fact]
    public async Task Unwatched_publications_do_not_wake_the_permission_reader()
    {
        using var store = new SqliteStore(":memory:");
        var clock = new FakeClock();
        await using var kernel = Microkernel.Open(store, clock, Services.Charter, FakeClock.Retry, FakeClock.Lease);
        await using var config = kernel.Attach(kernel.Members[1]);
        await using var window = kernel.Attach(kernel.Members[3]);
        var views = new ViewService(store);
        var before = views.Permissions.Read([]);
        var reader = await WindowAsks.OpenAsync(window, FakeClock.Lease, clock);
        await config.SendAdmittedAsync(new(ConfigurationService.Changed, "settings")).WaitAsync(Patience.Token);
        var run = reader.RunAsync(_ => { }, _ => Assert.Fail(), views.Watch);
        await views.Ready.WaitAsync(Patience.Token);
        Assert.False(before.Changed.IsCompleted);
        await config.SendAdmittedAsync(await Configuration.Tests.GateCard.Question(kernel, config, clock)).WaitAsync(Patience.Token);
        await before.Changed.WaitAsync(Patience.Token);
        await reader.CloseAsync(Task.CompletedTask);
        await run.WaitAsync(Patience.Token);
    }

    [Fact]
    public void Only_delivered_rows_occupy_a_tail_and_one_new_resolution_leaves_other_sessions_intact()
    {
        using var store = new SqliteStore(":memory:");
        var batch = Cards(12);
        var other = batch.Messages[2];
        batch.Messages[2] = other with { Message = other.Message with { Body = other.Message.Body.Replace("\"s\"", "\"other\"") } };
        batch.Closed.Remove(4);
        store.Commit(batch);
        var views = new ViewService(store);
        foreach (var message in batch.Messages.Where(m => views.Watch.Kinds.Contains(m.Message.Kind)).SkipLast(1))
            views.Watch.Row(new(message, message.Seq, 0, 0, null, false, default, false));
        var first = views.Permissions.Read([]).Receipts;
        Assert.Equal([13L, 12, 11, 10, 9, 8, 7, 6, 3], first.Select(r => r.Card.Seq));
        store.Commit(new Changes { Closed = { [4] = new(4, null, Kinds.Ended, null, null) } });
        var next = views.Permissions.Read([]).Receipts;
        Assert.Equal([4L, 13, 12, 11, 10, 9, 8, 7, 3], next.Select(r => r.Card.Seq));
        Assert.Same(first.Last(), next.Last());
    }

    [Fact]
    public void The_card_names_only_offered_answers_and_its_action_survives_resolution()
    {
        using var store = new SqliteStore(":memory:");
        var batch = Cards(1);
        batch.Closed.Clear();
        store.Commit(batch);
        var book = new ViewService(store).Permissions;
        var card = Assert.Single(book.Read([new(batch.Messages.Last(), 2, new TaskCompletionSource().Task)]).Cards);
        var choices = card.Choices;
        Assert.Equal(["refuse", "always"], choices.Select(c => c.Key));
        Assert.Equal("machine", choices.Last().Args!["scope"]);
        var handBack = card with { Kind = RuntimeProtocol.HandBack };
        var receipt = JsonSerializer.SerializeToElement(handBack with { Choices = [] }, Messages.Json);
        Assert.False(receipt.TryGetProperty("prompt", out _));
        Assert.Equal("door.handBack", receipt.GetProperty("action").GetProperty("key").GetString());
    }

    [Fact]
    public async Task A_receipt_waits_for_the_gate_and_a_late_acknowledgement_cannot_replace_the_reduction()
    {
        using var store = new SqliteStore(":memory:");
        var views = new ViewService(store);
        var book = views.Permissions;
        var opening = book.Read([]);
        Assert.Empty(opening.Receipts);
        var first = Cards(2);
        var requested = new Stored(5, 3, default, new(ConfigurationService.Answer, "window")
            { Re = 4, Attrs = Attrs.None.With("answer", "always").With("scope", "machine") });
        first.Messages.Add(requested);
        first.Closed[4] = new(4, requested, null, null, null);
        store.Commit(first);
        foreach (var row in first.Messages.Where(m => views.Watch.Kinds.Contains(m.Message.Kind)))
            views.Watch.Row(new(row, row.Seq, 0, 0, null, false, default, false));
        await opening.Changed.WaitAsync(Patience.Token);
        var pending = book.Read([]).Receipts.First();
        Assert.Equal("views.pending", pending.Outcome.Key);
        var (_, receipts, changed) = book.Read([]);
        Assert.Same(pending, receipts.First());
        var second = new Changes();
        var final = new Stored(6, 2, default, new(ConfigurationService.Answer, "work")
            { Re = 2, Text = "edited", Attrs = Attrs.None.With("answer", "once") });
        second.Messages.Add(final);
        second.Closed.Add(2, new(2, final, null, null, null));
        second.Messages.Add(requested with { Seq = 7 });
        second.Decisions.Add(new(7, default, "late", []));
        store.Commit(second);
        await changed.WaitAsync(Patience.Token);
        var receipt = book.Read([]).Receipts.First();
        Assert.Equal(("views.allowedOnce", "edited", 7L, "held"), (receipt.Outcome.Key, receipt.Text, receipt.Late, receipt.Card.Input));
        Assert.Equal(Kinds.Interrupted, book.Read([]).Receipts.Last().Word);
    }

    [Fact]
    public void Closing_refuses_the_outstanding_inputs_and_preserves_the_taken_one()
    {
        using var store = new SqliteStore(":memory:");
        var views = new ViewService(store);
        views.Watch.CaughtUp(0);
        SessionFact[] facts = [
            new Requested("s", "builder", new(), "work", "build", null),
            new Entered("s", new(1, Entry.Brief, "build")),
            new RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0),
            new TurnStarted("s", 1, 1, 1), new Entered("s", new(2, Entry.Message, "queued")),
            new Entered("s", new(3, Entry.Message, "offered"), 1), new TurnEnded("s", 1, 1, null, "yielded"),
            new RunClosed("s", 1, "finished", RunCause.Runtime), new Closed("s", "built"), new Became("s", SessionState.Done),
        ];
        foreach (var (n, fact) in facts.Index())
            views.Watch.Row(new(new(n + 1, null, default, fact.ToMessage()), n + 1, 0, 0, null, false, default, false));
        var rows = views.Open(new("session/s")).Rows;
        Assert.Equal(["status.taken", "status.notDelivered", "status.notDelivered"], rows.Where(r => r.Kind == "entry").Select(r => r.State?.Key));
        Assert.Empty(rows.Single(r => r.Kind == "session").Queue!);
    }

    [Fact]
    public void Only_protocol_reasons_get_catalogue_words()
    {
        using var store = new SqliteStore(":memory:");
        var views = new ViewService(store);
        views.Watch.CaughtUp(0);
        SessionFact[] facts = [
            new Requested("s", "builder", new(), "work", "build", null),
            new Entered("s", new(1, Entry.Brief, "build")),
            new RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0),
            new TurnStarted("s", 1, 1, 1), new TurnEnded("s", 1, 1, null, "yielded"),
            new RunClosed("s", 1, "stop", RunCause.Death),
        ];
        foreach (var (n, fact) in facts.Index())
            views.Watch.Row(new(new(n + 1, null, default, fact.ToMessage()), n + 1, 0, 0, null, false, default, false));
        var rows = views.Open(new("session/s")).Rows;
        Assert.Equal("status.yielded", rows.Single(r => r.Kind == "turn").State?.Key);
        Assert.Equal("views.noReport", rows.Single(r => r.Kind == "turn").Detail?.Key);
        var run = rows.Single(r => r.Kind == "run").Evidence;
        Assert.Equal("status.death", run.Cause?.Key);
        Assert.Null(run.ExitReason);
        var collision = new RunClosed("s", 2, "closed by the runtime", RunCause.Runtime);
        Assert.Null((run with { Exit = collision }).ExitReason);
    }

    [Fact]
    public void The_session_row_offers_exactly_the_verbs_the_machine_accepts_after_each_fact()
    {
        using var store = new SqliteStore(":memory:");
        var views = new ViewService(store);
        views.Watch.CaughtUp(0);
        var act = new ActId(1, 1, "return");
        (string Name, Verb Verb)[] presses = [
            ("send", new Verb.Say("wake")), ("interrupt", new Verb.Interrupt()), ("stop", new Verb.Stop()), ("resume", new Verb.Resume()),
        ];
        SessionFact[] facts = [
            new Requested("s", "builder", new(), "work", "build", null),
            .. Enum.GetValues<SessionState>().Select(state => new Became("s", state)),
            new Became("s", SessionState.WaitingOnPerson), new Waiting("s", null, null, true, 1, default),
            new Entered("s", new(1, Entry.Message, "wake")), new Became("s", SessionState.Starting),
            new RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0),
            new TurnStarted("s", 1, 1, 1), new Became("s", SessionState.Working),
            new ActIntended("s", act, ActClass.Door, Session.HandBack, "done", Catch.Decided), new Became("s", SessionState.Acting),
            new ActEnded("s", act, ActEnd.Done, new(2, Entry.ActResult, "ok")), new TurnEnded("s", 1, 1, null, "yielded"),
            new Requested("t", "builder", new(), "work", "build", null),
            new ActIntended("t", act, ActClass.Door, "inspect", "read", Catch.Decided), new Became("t", SessionState.Stopped),
            new ActEnded("t", act, ActEnd.Done, new(1, Entry.ActResult, "ok")),
        ];
        var table = new SessionTable();
        foreach (var (index, fact) in facts.Index())
        {
            var seq = index + 1;
            views.Watch.Row(new(new(seq, null, default, fact.ToMessage()), seq, 0, 0, null, false, default, false));
            table = table.Fold(fact, seq);
            var session = table.Sessions[fact.Session];
            var row = views.Open(new("home")).Rows.Single(r => r.Id == $"session/{session.Id}");
            if (fact is Waiting)
            {
                var history = views.Open(new("session/s")).Rows.Single(r => r.Kind == "limit");
                Assert.Equal("views.probeAt", history.AttemptAt?.Key);
                Assert.Equal(history.AttemptAt, row.AttemptAt);
            }
            if (fact is Entered)
            {
                Assert.Null(row.Limit);
                Assert.Equal("wake", Assert.Single(row.Queue!).Text);
            }
            var accepted = presses.Where(p => !Machine.On(session, p.Verb, p.Verb).Then.Any(a => a is Do.Refuse));
            Assert.Equal(accepted.Select(p => p.Name).Order(), row.Acts.Order());
        }
    }

    [Fact]
    public async Task The_page_keeps_conversation_evidence_after_a_trim_and_the_list_includes_other_sessions()
    {
        using var store = new SqliteStore(":memory:");
        var clock = new FakeClock();
        await using var kernel = Microkernel.Open(store, clock, Services.Charter, FakeClock.Retry, FakeClock.Lease);
        await using var runtime = kernel.Attach(kernel.Members[2]);
        await using var window = kernel.Attach(kernel.Members[3]);
        var views = new ViewService(store);
        var reader = await WindowAsks.OpenAsync(window, FakeClock.Lease, clock).WaitAsync(Patience.Token);
        var act = new ActId(1, 1, "same");
        var ask = new Cast("provider", "requested", "low");
        SessionFact[] facts = [
            new Requested("a", "builder", new(), "work", "保留 {brief}", ask),
            new Opened("a", 1, "builder", new(), ask, 7),
            new Entered("a", new(1, Entry.Brief, "保留 {brief}")),
            new RunOpening("a", 1, 1, "first"), new RunWaiting("a", 1), new RunOpening("a", 1, 1, "retry"),
            new RunOpened("a", 1, ask, null, Opening.Refused, Seeding.Native, [], 100, 0) { Pinned = true },
            new TurnStarted("a", 1, 1, 1), new Became("a", SessionState.Working),
            new TurnRan("a", 1, 1, new(1, "provider", null, "actual", null)),
            new TurnRan("a", 1, 1, new(1, "provider", null, null, "high")),
            new Used("a", 1, 1, new(1, 100, 20)),
            new ActIntended("a", act, ActClass.Other, null, "input", Catch.Seen),
            new ActEnded("a", act, ActEnd.Done, new(2, Entry.ActResult, "result", "kept")),
            new Entered("a", new(3, Entry.Thought, "thinking")),
            new Entered("a", new(4, Entry.Message, "next"), 1), new Deferred("a", 4),
            new Trimmed("a", 1, 1, "thoughts", new(90, 0, 80, null), [new(3, 3)]),
            new Trimmed("a", 1, 1, "heads", new(90, 0, 80, null), [new(2, 2, 5)], Head: 3),
            new Deferred("a", 5), // Exercise a pending number with no transcript row.
            new Requested("b", "reviewer", new(), "other", "review", null),
        ];
        foreach (var fact in facts) await runtime.SendAdmittedAsync(fact.ToMessage()).WaitAsync(Patience.Token);
        Assert.Throws<InvalidOperationException>(() => views.Open(new("home")));
        var run = reader.RunAsync(_ => Assert.Fail(), _ => Assert.Fail(), views.Watch);
        await (await Task.WhenAny(views.Ready, run).WaitAsync(Patience.Token));
        await reader.CloseAsync(Task.CompletedTask);
        await run.WaitAsync(Patience.Token);

        var rows = views.Open(new("session/a")).Rows;
        Row Only(string kind) => Assert.Single(rows, r => r.Kind == kind);
        Assert.Equal(["sessions", "place/session/a"], Only("shell").Children);
        Assert.Equal(["session/b", "session/a"], Only("list").Children);
        Assert.Equal("active", JsonSerializer.SerializeToElement(rows.Single(r => r.Id == "session/a"), Messages.Json).GetProperty("section").GetString());
        Assert.Equal("保留 {brief}", rows.Single(r => r.Id == "session/a").Text);
        Assert.Equal("views.state.Working", rows.Single(r => r.Id == "session/a").Detail?.Key);
        Assert.Equal(["first", "retry"], Only("run").Evidence.Launches);
        Assert.Null(Only("run").Wait);
        Assert.True(Only("run").Evidence.Opening!.Pinned);
        var turn = Only("turn").Evidence;
        Assert.Equal((ask, "actual", "high", 20L), (turn.Requested, turn.Ran!.Model, turn.Ran.Effort, turn.Usage!.Output));
        var report = Only("turn").Detail!;
        Assert.Equal(("views.ran", turn.Ran.Model, turn.Ran.Effort), (report.Key, report.Args!["model"], report.Args["effort"]));
        Assert.Equal(("input", "kept"), (Only("act").Evidence.Intent!.Input, Only("act").Evidence.Entry!.Kept));
        Assert.Empty(Only("act").Acts);
        Assert.Equal("next", rows.Single(r => r.Id == "session/a").Latest);
        Assert.Equal("status.queued", rows.Single(r => r.Text == "next").State?.Key);
        Assert.DoesNotContain(rows, r => r.Evidence.Entry?.N == 5);
        Assert.Contains(rows, r => r.Text == "thinking");
        Assert.Contains(rows, r => r.Evidence.Trim?.Step == "thoughts");
        var shortPage = views.Open(new("session/a", 2));
        Assert.Equal(3, shortPage.Rows.Single(r => r.Kind == "page").Children.Count);
        Assert.Single(shortPage.Rows, r => r.Kind == "earlier");
        Assert.Equal(Only("page").Children, views.Open(new("session/a", rows.Count)).Rows.Single(r => r.Kind == "page").Children);
        Assert.DoesNotContain(views.Open(new("home")).Rows, r => r.Kind == "entry");
        Type[] statuses = [typeof(Opening), typeof(RunCause), typeof(InterruptSource), typeof(ActClass), typeof(Catch), typeof(ActEnd), typeof(LimitStep)];
        var keys = rows.Select(r => r.Words.Key).Concat(Enum.GetNames<SessionState>().Select(s => $"views.state.{s}"))
            .Concat(statuses.SelectMany(Enum.GetNames).Select(s => $"status.{JsonNamingPolicy.CamelCase.ConvertName(s)}"));
        foreach (var language in new[] { "en", "zh-Hans" })
        {
            var file = Path.Combine(AppContext.BaseDirectory, "locales", $"{language}.json");
            var catalogue = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))!;
            Assert.All(keys.Concat(["views.replaying", "views.restarting", "views.quitting"]), key => Assert.NotEmpty(catalogue[key]));
        }
    }
}
