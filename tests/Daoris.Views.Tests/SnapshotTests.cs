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
    public void Home_names_the_latest_session_only_after_replay_and_supplies_its_own_empty_words()
    {
        var views = new ViewService(_ => null);
        views.Watch.CaughtUp(0);
        var empty = views.Open(new("home")).Rows.Single(r => r.Kind == "page");
        Assert.Equal("empty", empty.Detail?.Key);
        var start = new Requested("s", "builder", new(), "work", "build", null);
        views.Watch.Row(new(new(1, null, default, start.ToMessage()), 1, 0, 0, null, false, default, false));
        var home = views.Paint()!.Upsert.Single(r => r.Kind == "page");
        Assert.Null(home.Detail);
        Assert.Equal(["session/s"], home.Children);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_shared_queue_kind_and_an_unreadable_body_do_not_make_permission_cards(bool pending)
    {
        using var store = new SqliteStore(":memory:");
        var batch = Cards(pending ? 5 : 13);
        batch.Messages[2] = batch.Messages[2] with { From = 7 };
        batch.Messages[3] = batch.Messages[3] with { Message = batch.Messages[3].Message with { Body = "ordinary" } };
        batch.Messages[4] = batch.Messages[4] with { Message = batch.Messages[4].Message with { Re = 1 } };
        foreach (var (i, record) in batch.Messages.Index().Skip(6).ToArray())
            batch.Messages[i] = record with { Message = record.Message with { Body = """{"session":"s","doors":42}""" } };
        var end = batch.Closed[7];
        if (pending) batch.Closed.Remove(7);
        store.Commit(batch);
        var receipts = new PermissionReceipts(store.History);
        Assert.Equal(6, Assert.Single(receipts.Read()).Card.Seq);
        if (pending) store.Commit(new Changes { Closed = { [7] = end } });
        Assert.False(receipts.Changed.IsCompleted);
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

    [Fact]
    public void The_card_only_names_answers_in_the_ask()
    {
        using var store = new SqliteStore(":memory:");
        var batch = Cards(1);
        batch.Closed.Clear();
        store.Commit(batch);
        var book = new PermissionReceipts(store.History);
        book.Read();
        var choices = Assert.Single(book.Live([new(batch.Messages.Last(), 2, new TaskCompletionSource().Task)])).Choices;
        Assert.Equal(["refuse", "always"], choices.Select(c => c.Key));
        Assert.Equal("machine", choices.Last().Args!["scope"]);
    }

    [Fact]
    public void A_receipt_waits_for_the_gate_and_a_late_acknowledgement_cannot_replace_the_reduction()
    {
        using var store = new SqliteStore(":memory:");
        var book = new PermissionReceipts(store.History);
        var first = Cards(2);
        var requested = new Stored(5, 3, default, new(ConfigurationService.Answer, "window")
            { Re = 4, Attrs = Attrs.None.With("answer", "always").With("scope", "machine") });
        first.Messages.Add(requested);
        first.Closed[4] = new(4, requested, null, null, null);
        store.Commit(first);
        var pending = book.Read().First();
        Assert.Equal("views.pending", pending.Outcome.Key);
        Assert.Equal(pending, book.Read().First());
        var changed = book.Changed;
        var second = new Changes();
        var final = new Stored(6, 2, default, new(ConfigurationService.Answer, "work")
            { Re = 2, Text = "edited", Attrs = Attrs.None.With("answer", "once") });
        second.Messages.Add(final);
        second.Closed.Add(2, new(2, final, null, null, null));
        second.Messages.Add(requested with { Seq = 7 });
        second.Decisions.Add(new(7, default, "late", []));
        store.Commit(second);
        Assert.True(changed.IsCompleted);
        var receipt = book.Read().First();
        Assert.Equal(("once", "edited", 7L, "held"), (receipt.Outcome.Key, receipt.Text, receipt.Late, receipt.Card.Input));
        Assert.Equal(Kinds.Interrupted, book.Read().Last().Word);
    }

    [Fact]
    public void Only_protocol_reasons_get_catalogue_words()
    {
        var views = new ViewService(_ => null);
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
        var run = rows.Single(r => r.Kind == "run").Evidence;
        Assert.Equal("status.death", run.Cause?.Key);
        Assert.Null(run.ExitReason);
        var collision = new RunClosed("s", 2, "closed by the runtime", RunCause.Runtime);
        Assert.Null((run with { Exit = collision }).ExitReason);
    }

    [Fact]
    public void The_session_row_offers_exactly_the_verbs_the_machine_accepts_after_each_fact()
    {
        var views = new ViewService(_ => null);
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
        var views = new ViewService(store.Ending);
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
