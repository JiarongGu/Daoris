using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;
using Daoris.Runtime;
using Daoris.Runtime.Protocol;
using Daoris.Runtime.Tests;
using Daoris.Testing;
using Daoris.Views.Display;
using Xunit;
using static Daoris.Runtime.SessionFact;
using static Daoris.Views.Tests.TaskFacts;

namespace Daoris.Views.Tests;

public sealed class SnapshotTests
{
    /// <summary>A contribution draws on a worker of its own, so a test waits for the paint that brings what it expects.</summary>
    static async Task<Row[]> Panels(ViewService views, Func<Row[], bool> drawn)
    {
        while (true)
        {
            Row[] here = [.. views.Open(new("home")).Rows.Where(r => r.Panel is not null)];
            if (drawn(here)) return here;
            await views.Changed.WaitAsync(Patience.Token);
        }
    }

    static async Task<ChangeMsg> Painted(ViewService views)
    {
        while (true)
        {
            await views.Changed.WaitAsync(Patience.Token);
            if (views.Paint() is { } change) return change;
        }
    }

    [Fact]
    public async Task An_extension_follows_its_kinds_on_replay_and_replaces_or_withdraws_its_panel_in_the_same_watch()
    {
        const string said = "gallery.said@1";
        const string clear = "gallery.clear@1";
        var gallery = DisplaySource.Follow("gallery", [said, clear], (string?)null,
            (text, read) => read.Message.Message.Kind == clear ? null : text + read.Message.Message.Text,
            text => text is null ? null : new("Album", Show.Text(text)) { Place = "home", Target = "session/s" });
        static string? Words(Row row) => row.Panel?.Blocks[0].Text?.Text;
        using var views = new ViewService((_, _, _) => [], displays: [gallery]);
        long pos = 0;
        void Send(Message message)
        {
            Assert.Contains(message.Kind, views.Watch.Kinds);
            views.Watch.Row(new(new(++pos, null, default, message), pos, 0, 0, null, false, default, false));
        }
        Send(new(said, "item") { Text = "First" });
        views.Watch.CaughtUp(pos);
        var first = Assert.Single(await Panels(views, here => here.Length > 0));
        Assert.Equal("First", Words(first));
        Send(new(said, "item") { Text = " edition" });
        var next = Assert.Single((await Painted(views)).Upsert);
        Assert.Equal((first.Id, "First edition", "session/s"), (next.Id, Words(next), next.Panel?.Target));
        Assert.DoesNotContain(views.Open(new("settings")).Rows, r => r.Panel is not null);
        Send(new(said, "item") { Text = "!" });
        await Panels(views, here => here.Any(r => Words(r) == "First edition!"));
        Send(new(clear, "item"));
        Assert.Equal([first.Id, "panels"], (await Painted(views)).Remove.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_display_keeps_a_panel_for_each_place_and_one_that_fails_stops_alone_with_what_it_last_showed()
    {
        const string said = "gallery.said@1";
        var bySession = DisplaySource.Follow("notes", [said], ImmutableList<string>.Empty,
            (notes, read) => notes.Add(read.Message.Message.Text!),
            notes => new("Notes", Show.List([.. notes.Select(note => new Item(note))]), DisplayBlock.Of("gallery.wall", new { hung = notes.Count }, "On the wall"))
                { Place = "home", Summary = notes[^1] },
            read => read.Message.Message.Subject);
        var brittle = DisplaySource.Follow("brittle", [said], 0,
            (count, read) => read.Message.Message.Text == "break" ? throw new InvalidOperationException("Out of frames.") : count + 1,
            count => new("Count", Show.Stats(new Stat("Pictures", count))) { Place = "home" });
        using var views = new ViewService((_, _, _) => [], displays: [bySession, brittle]);
        long pos = 0;
        void Send(string subject, string text) =>
            views.Watch.Row(new(new(++pos, null, default, new(said, subject) { Text = text }), pos, 0, 0, null, false, default, false));
        Send("a", "First");
        Send("b", "Second");
        views.Watch.CaughtUp(pos);
        Assert.Equal(["panel/notes/a", "panel/notes/b", "panel/brittle"], (await Panels(views, here => here.Length == 3)).Select(r => r.Id));

        Send("a", "break");
        Send("a", "Third");
        var after = await Panels(views, here => here[0].Panel!.Summary!.Text == "Third" && here[2].Panel!.Trouble is not null);
        Assert.Equal(3, after[0].Panel!.Blocks[1].Data!.Value.GetProperty("hung").GetInt32());
        Assert.Equal("Second", after[1].Panel!.Summary!.Text);
        Assert.Equal("Out of frames.", after[2].Panel!.Trouble);
        Assert.Equal(2, after[2].Panel!.Blocks[0].Data!.Value.GetProperty("stats")[0].GetProperty("value").GetInt32());
    }

    [Fact]
    public async Task A_display_that_takes_long_is_late_alone_and_one_that_never_returns_is_stopped_with_what_it_last_showed()
    {
        const string said = "gallery.said@1";
        using var entered = new SemaphoreSlim(0);
        using var leave = new ManualResetEventSlim();
        DisplaySource Count(string id, Action before) => DisplaySource.Follow(id, [said], 0, (count, _) => { before(); return count + 1; },
            count => new("Count", Show.Text($"{count} so far")) { Place = "home" });
        static string? Words(Row row) => row.Panel!.Blocks[0].Text?.Text;
        var clock = new FakeClock();
        using var views = new ViewService((_, _, _) => [], clock, [Count("slow", () => { entered.Release(); leave.Wait(); }), Count("quick", () => { })]);
        long pos = 0;
        void Send() => views.Watch.Row(new(new(++pos, null, default, new(said, "item")), pos, 0, 0, null, false, default, false));
        try
        {
            Send();
            await entered.WaitAsync(Patience.Token);
            views.Watch.CaughtUp(pos);
            Assert.Equal("panel/quick", Assert.Single(await Panels(views, here => here.Length > 0)).Id);   // The window opens while the other is still at it.
            leave.Set();
            Assert.Equal(["1 so far", "1 so far"], (await Panels(views, here => here.Length == 2)).Select(Words));

            leave.Reset();
            while (entered.Wait(0)) { }
            Send();
            await entered.WaitAsync(Patience.Token);
            await Panels(views, here => Words(here[1]) == "2 so far");
            clock.Now += TimeSpan.FromMinutes(1);
            var stopped = await Panels(views, here => here[0].Panel!.Trouble is not null);
            Assert.Equal("1 so far", Words(stopped[0]));
            leave.Set();
            Send();
            Assert.Equal("1 so far", Words((await Panels(views, here => Words(here[1]) == "3 so far"))[0]));
        }
        finally { leave.Set(); }
    }

    [Fact]
    public void Home_opens_another_page_of_edges_or_evidence_without_shipping_the_whole_fold()
    {
        var (views, fold) = Watch();
        var repos = new[] { new Repository("app", "/work/app", "main", null), new Repository("lib", "/work/lib", "main", null) };
        fold(new(ConfigurationService.Loaded, "settings") { Body = JsonSerializer.Serialize(new { repositories = repos }, Messages.Json) });
        var keys = Enumerable.Range(0, 31).Select(i => "key" + i).ToArray();
        var scans = repos.Select(repository => new
        {
            repository, coverage = new { repo = repository.Name, commit = "tip", unreadable = Array.Empty<object>(), notes = Array.Empty<object>() },
            declaration = new { kinds = Array.Empty<string>() },
            files = keys.Select(path => new { path, reader = "declared", blob = "blob", found = keys.Select(key => new
                { side = repository.Name == "lib" ? "provides" : "consumes", surface = new { kind = "api", key }, line = 1 }) }),
        });
        fold(new("map.scanned@1", "map") { Body = JsonSerializer.Serialize(scans, Messages.Json) });
        Row[] Edges(string id, int page)
        {
            var pages = new Dictionary<string, int> { [id] = page };
            return [.. views.Open(new("home", Pages: pages)).Rows.Where(r => r.Dependency?.Edge.Consumer == "app" && r.Text == "lib")];
        }
        var first = Edges("map/app", 0);
        Assert.InRange(first.Length, 1, keys.Length - 1);
        Assert.Equal(keys.Order(), first.Concat(Edges("map/app", 1)).Select(r => r.Dependency!.Edge.Surface.Key).Order());
        var locations = first[0].Dependency!.Consumed;
        Assert.InRange(locations.Count, 1, keys.Length - 1);
        var second = Edges(first[0].Id, 1).Single(row => row.Id == first[0].Id).Dependency!;
        Assert.Equal(keys.Order(), locations.Concat(second.Consumed).Select(l => l.Path).Order());
        Assert.Equal(locations.Count, first[0].Dependency!.Provided.Count);
        Assert.Contains("reject", first[0].Acts);

        fold(Open(repository: "app", brief: "key0 key1"));
        var pages = new Dictionary<string, int> { ["impact/a/app/lib/api/key0"] = 1 };
        var impact = views.Open(new("home", Pages: pages)).Rows.Single(r => r.Id == "task/a").Task!.Impact!;
        Assert.Equal([1, 0], impact.Edges.OrderBy(e => e.Edge.Surface.Key).Select(e => e.LocationPage));
    }

    [Fact]
    public void A_correction_updates_both_pending_repositories_and_only_matching_task_evidence_until_deregistration()
    {
        var (views, fold) = Watch();
        fold(new(ConfigurationService.Loaded, "settings") { Body = """
            {"repositories":[{"name":"app","folder":"/work/app","line":"main"},{"name":"lib","folder":"/work/lib","line":"main"}]}
            """ });
        fold(Open());
        var rows = views.Open(new("home")).Rows;
        Assert.Equal(2, rows.Count(row => row.State?.Key == "map.pending"));
        foreach (var key in new[] { "word", "words" })
            fold(new("map.corrected@1", "app") { Body = JsonSerializer.Serialize(new { act = "pin",
                edge = new { consumer = "app", provider = "lib", surface = new { kind = "schema", key } }, reason = key, by = "person" }) });
        var update = views.Paint()!.Upsert;
        var impact = update.Single(r => r.Kind == "task").Task!.Impact!;
        Assert.Equal(["lib", "app"], impact.Affected);
        Assert.Equal("words", Assert.Single(Assert.Single(impact.Edges).History).Reason);
        var changes = update.Where(row => row.Kind == "dependency").ToArray();
        Assert.Equal(["app", "app", "lib", "lib"], changes.Select(r => r.Text).Order());
        Assert.All(changes, row => Assert.Equal("map.pinnedNoEvidence", row.State?.Key));
        Assert.All(changes, row => Assert.Equal(["restore"], row.Acts));
        fold(new(ConfigurationService.Changed, "settings") { Body = """{"repositories":[]}""" });
        var removed = views.Paint()!.Remove;
        Assert.All(changes, row => Assert.Contains(row.Id, removed));
    }

    [Fact]
    public void The_settings_row_says_which_starter_roles_were_copied_and_where_or_that_none_could_be_and_why_until_the_next_copy()
    {
        var (views, fold) = Watch();
        string? Shown() => views.Open(new("settings")).Rows.Single(r => r.Id == "settings").Text;
        fold(new(ConfigurationService.Loaded, "settings") { Body = """{"revision":"r1","repositories":[]}""" });
        fold(new(ConfigurationService.Changed, "settings") { Body = """
            {"revision":"r1","repositories":[],"cause":{"is":"starter","templates":[],"unfilled":["lead","builder"],"file":"settings/machine.json","reason":"no ready account"},"changed":{}}
            """ });
        Assert.Contains("lead, builder", Shown());
        Assert.Contains("no ready account", Shown());
        fold(new(ConfigurationService.Changed, "settings") { Body = """
            {"revision":"r2","repositories":[],"cause":{"is":"starter","templates":["lead","builder"],"unfilled":[],"file":"settings/machine.json"},"changed":{}}
            """ });
        Assert.Contains("lead, builder", Shown());
        Assert.Contains("settings/machine.json", Shown());
        Assert.DoesNotContain("no ready account", Shown());
        fold(new(ConfigurationService.Changed, "settings") { Body = """{"revision":"r3","repositories":[],"cause":{"is":"edit"},"changed":{}}""" });
        Assert.Contains("settings/machine.json", Shown());
    }

    [Fact]
    public void A_verdict_updates_only_its_scope_and_carries_the_actual_reader_and_findings()
    {
        object Scope(string scope) => new { name = "review", role = "critic", minutes = 10, scope };
        var (views, fold) = Submitted([Scope("wide"), Scope("close")]);
        fold(new("delivery.check@1", "a") { Re = 7, Body = JsonSerializer.Serialize(new
        {
            commit = "c-one", tree = "one", check = Scope("close"), state = "failed",
            review = new { session = "73", provider = "east", family = "oak", model = "oak-4", effort = "high",
                fallback = true, revision = "settings", patch = "p", verdict = "fix", findings = "Keep {枝}" },
        }) });
        var checks = views.Open(new("home")).Rows.Single(r => r.Kind == "task").Task!.Requirements!;
        Assert.Equal("views.check.pending", checks[0].State.Key);
        Assert.Equal("close", checks[1].Scope);
        var review = checks[1].Review!;
        Assert.Equal(("views.review.fix", "73", "Keep {枝}"), (review.Verdict.Key, review.Session, review.Findings));
    }

    [Fact]
    public void Home_replaces_a_pending_requirement_with_evidence_for_this_claim_only()
    {
        var history = new History();
        var (views, fold) = Submitted(history: history);
        var task = views.Open(new("home")).Rows.Single(r => r.Kind == "task").Task!;
        Assert.Equal("views.check.pending", Assert.Single(task.Requirements!).State.Key);
        fold(Result("one", "failed"));
        fold(Result("one", "passed") with { Re = 6 });
        var check = Assert.Single(views.Paint()!.Upsert.Single(r => r.Kind == "task").Task!.Requirements!);
        Assert.Equal(("tests", "views.check.failed", "raw {文}"), (check.Name, check.State.Key, check.Output));
        fold(Pin("second", checks: []));
        var updated = views.Paint()!.Upsert.Single(r => r.Kind == "task").Task!;
        Assert.Null(updated.Requirements);
        var earlier = Assert.Single(history.Read().Entries, row => row.Checks is [{ Output: not null }]);
        Assert.Equal(task.Pin, earlier.Pin);
        Assert.Equal(updated.Previous, earlier.Pin);
        Assert.Equal(check, Assert.Single(earlier.Checks!));
    }

    [Fact]
    public void Stopping_an_unfinished_proof_leaves_its_final_evidence_in_history()
    {
        var history = new History();
        var (views, fold) = Submitted(history: history);
        fold(new("task.noted@1", "a") { Body = """{"author":"person","action":"stop","text":""}""" });
        fold(new("delivery.finished@1", "a") { Re = 7, Body = "stopped" });
        var task = views.Open(new("home")).Rows.Single(r => r.Kind == "task").Task!;
        Assert.Equal(["views.check.pending", "views.check.notRun"], history.Read().Entries.SelectMany(e => e.Checks ?? []).Select(c => c.State.Key));
        Assert.Equal("views.check.notRun", Assert.Single(task.Requirements!).State.Key);
    }

    [Fact]
    public void Home_grafts_parts_in_order_and_each_return_clears_the_waits_on_it()
    {
        var history = new History();
        var (views, fold) = Watch(history: history);
        fold(Open("a"));
        fold(Open("b"));
        views.Open(new("home"));
        fold(Open("c", "a", within: true, title: "Words first"));
        fold(Open("d", "a", ["c"], within: true));
        var change = views.Paint()!.Upsert;
        Assert.Equal(["task/a", "task/b"], change.Single(r => r.Id == "sessions").Children);
        var parent = change.Single(r => r.Id == "task/a");
        Assert.Equal(["task/c", "task/d"], parent.Children);
        Assert.Equal("views.task.waiting", parent.State!.Key);
        var sibling = change.Single(r => r.Id == "task/d");
        Assert.Equal("views.task.waiting", sibling.State!.Key);
        Assert.Equal(parent.Children, parent.Task!.Blockers.Select(b => b.Target));
        Assert.Equal("Words first", change.Single(r => r.Id == "task/c").Text);
        Assert.Equal("task/c", Assert.Single(sibling.Task!.Blockers).Target);
        fold(new("task.claimed@1", "c") { Body = "12" });
        fold(new("task.returning@1", "c") { Body = "done" });
        fold(new("task.returned@1", "c"));
        var back = views.Paint()!.Upsert.ToDictionary(r => r.Id);
        Assert.Equal(("task/d", "views.task.waiting"), (Assert.Single(back["task/a"].Task!.Blockers).Target, back["task/a"].State!.Key));
        Assert.Empty(back["task/d"].Task!.Blockers);
        Assert.Equal("views.task.ready", back["task/d"].State!.Key);
        fold(new("task.noted@1", "a") { Body = """{"author":"service:work","text":"Task c","action":"reply","task":"c"}""" });
        Assert.Equal("task/d", Assert.Single(history.Read().Entries[^1].WaitingFor!).Target);
        Assert.Equal(parent.Children, views.Open(new("home")).Rows.Single(r => r.Id == "task/a").Children);
    }

    [Fact]
    public void A_note_brings_its_task_to_the_front_and_keeps_the_author_in_the_change_and_snapshot()
    {
        var (views, fold) = Watch();
        fold(Open("a"));
        fold(Open("b"));
        Assert.Equal(["task/b", "task/a"], views.Open(new("home")).Rows.Single(r => r.Id == "sessions").Children);
        fold(new("task.claimed@1", "a") { Body = "12" });
        Assert.Equal(["task/a", "task/b"], views.Paint()!.Upsert.Single(r => r.Id == "sessions").Children);
        fold(new("task.noted@1", "b") { Body = """{"author":"person","text":"intervening"}""" });
        Assert.Equal(["task/b", "task/a"], views.Paint()!.Upsert.Single(r => r.Id == "sessions").Children);
        fold(new("task.noted@1", "a") { Body = """{"author":"session:14","text":"check {this}"}""" });
        var paint = views.Paint()!.Upsert;
        Assert.Equal(["task/a", "task/b"], paint.Single(r => r.Id == "sessions").Children);
        var row = Assert.Single(paint, r => r.Kind == "task");
        Assert.Equal("views.task.working", row.State?.Key);
        Assert.Equal("session/12", row.Task!.Holder);
        var note = Assert.Single(row.Task!.Notes);
        Assert.Equal(("14", "check {this}"), (note.Author.Args!["name"], note.Text));
        Assert.Equal(row.Version, views.Open(new("home")).Rows.Single(r => r.Id == row.Id).Version);
        fold(new("task.returning@1", "a") { Body = "done" });
        var returning = views.Paint()!.Upsert.Single(r => r.Id == row.Id);
        Assert.Equal("views.task.returning", returning.State?.Key);
        Assert.Equal("views.now.finishing", returning.Detail?.Key);
        fold(new("task.noted@1", "b") { Body = """{"author":"person","text":"later"}""" });
        fold(new("task.retrying@1", "a") { Re = returning.Evidence.Seq });
        var home = views.Open(new("home")).Rows;
        Assert.Equal(["task/b", "task/a"], home.Single(r => r.Id == "sessions").Children);
        Assert.Equal(returning.Evidence, home.Single(r => r.Id == row.Id).Evidence);
    }

    [Fact]
    public void The_sidebar_owns_the_only_session_list_and_Home_loses_its_empty_words_on_first_start()
    {
        var views = new ViewService((_, _, _) => throw new InvalidOperationException());
        views.Watch.CaughtUp(0);
        var empty = views.Open(new("home")).Rows.Single(r => r.Kind == "page");
        Assert.Equal("home.hint", empty.Detail?.Key);
        var start = new Requested("s", "builder", new(), "/work", "build", null);
        views.Watch.Row(new(new(1, null, default, start.ToMessage()), 1, 0, 0, null, false, default, false));
        var changes = views.Paint()!.Upsert;
        var home = changes.Single(r => r.Kind == "page");
        Assert.Null(home.Detail);
        Assert.Empty(home.Children);
        Assert.Equal(["session/s"], changes.Single(r => r.Id == "sessions").Children);
    }

    [Fact]
    public async Task A_window_cannot_publish_runtime_facts_or_direct_wakes_or_configuration_cards_and_loads()
    {
        using var store = new SqliteStore(":memory:");
        await using var kernel = Microkernel.Open(store, new FakeClock(), Host.Wiring.Core.Charter, FakeClock.Retry, FakeClock.Lease);
        await using var window = kernel.Attach(kernel.Members[3]);
        foreach (var kind in SessionFact.Watched.Concat([RuntimeProtocol.Park, RuntimeProtocol.WorkReady, RuntimeProtocol.Reset,
                     ConfigurationService.Loaded, ConfigurationService.Ask, ConfigurationService.Grant]))
            Assert.Equal(Verdict.Denied, (await window.SendAsync(new(kind, "work")).WaitAsync(Patience.Token)).Verdict);
    }

    internal static Stored Card(long seq, string session = "s") => new(seq, 2, default,
        new(ConfigurationService.Ask, "work") { Re = seq + 100, Request = true,
            Body = $$"""{"session":"{{session}}","kind":"publish","subject":"work","doors":["post"],"refuse":true,"always":["machine"],"held":1,"input":"held"}""" });

    internal static Message End(long seq, string word = "", Attrs? attrs = null) => new(Kinds.RequestClosed, "work")
        { Re = seq, Body = word, Attrs = attrs ?? Attrs.None };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Admissions_after_a_timer_or_hold_reach_the_watch_even_when_already_ended(bool timer)
    {
        using var store = new SqliteStore(":memory:");
        var clock = new FakeClock();
        var charter = Host.Wiring.Core.Charter;
        if (!timer) charter = charter with { Rules = charter.Rules.Add(new(0, Effect.Ask, new(ConfigurationService.Ask, []))) };
        await using var kernel = Microkernel.Open(store, clock, charter, FakeClock.Retry, FakeClock.Lease);
        await using var config = kernel.Attach(kernel.Members[1]);
        await using var window = kernel.Attach(kernel.Members[3]);
        var reader = await WindowAsks.OpenAsync(window, PressSeat.Desktop, FakeClock.Lease, clock);
        var question = await GateCard.Question(kernel, config, clock);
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
        var views = new ViewService(store.Broadcasts);
        views.Watch.CaughtUp(await Rig.Replay(window, views.Watch.Kinds, views.Watch.Row));
        var run = reader.TakeCardsAsync(_ => Assert.Fail(), _ => { });
        await reader.CloseAsync(Task.CompletedTask);
        await run.WaitAsync(Patience.Token);
        Assert.Equal(sent.Seq, Assert.Single(views.Open(new("home")).Rows, r => r.Kind == "receipt").Receipt!.Card.Seq);
    }

    internal static (ViewService Views, Action<Message> Fold) Watch(FakeClock? clock = null, History? history = null)
    {
        // A record's times and the window's clock agree, so no session reads as silent since year one.
        clock ??= new FakeClock();
        var record = new List<(long Pos, Stored Message)>();
        var views = new ViewService((_, _, through) => record.Where(row => row.Pos <= through), clock);
        views.Watch.CaughtUp(0);
        long pos = 0;
        void Fold(Message message)
        {
            var stored = new Stored(++pos, null, clock.Now, message);
            record.Add((pos, stored));
            history?.Apply(stored);
            if (views.Watch.Kinds.Contains(message.Kind))
                views.Watch.Row(new(stored, pos, 0, 0, null, false, default, false));
        }
        return (views, Fold);
    }

    [Fact]
    public void Only_the_open_place_gets_receipts_and_a_late_ack_does_not_reorder_them()
    {
        var (views, Fold) = Watch();
        foreach (var session in new[] { "s", "other" })
            Fold(new Requested(session, "builder", new(), "work", "build", null).ToMessage());
        for (var i = 3; i <= 13; i++) Fold(Card(i, i == 3 ? "other" : "s").Message);
        for (var i = 3; i <= 13; i++) if (i != 4) Fold(End(i, Kinds.Interrupted));
        long[] Shown(string place) => [.. views.Open(new(place)).Rows.Where(r => r.Receipt != null).Select(r => r.Receipt!.Card.Seq)];
        Assert.Equal([13L], Shown("home"));
        Assert.Equal([3L], Shown("session/other"));
        Assert.Equal([13L, 12, 11, 10, 9, 8, 7, 6], Shown("session/s"));
        Fold(End(4, Kinds.Ended));
        var change = views.Paint()!;
        Assert.Equal("receipt/6", Assert.Single(change.Remove));
        Assert.Equal("receipt/4", Assert.Single(change.Upsert).Id);
        Fold(new(Kinds.RequestLate, "work") { Re = 8, Body = "90" });
        Assert.Equal(90, Assert.Single(views.Paint()!.Upsert).Receipt!.Late);
        Assert.Equal([4L, 13, 12, 11, 10, 9, 8, 7], Shown("session/s"));
        Assert.Contains(5L, Shown("settings"));
        Assert.Equal(11, Shown("settings").Length);
    }

    [Fact]
    public void Reissuing_an_interrupted_card_survives_eviction_of_the_old_receipt()
    {
        var (views, Fold) = Watch();
        Fold(new Requested("s", "builder", new(), "work", "build", null).ToMessage());
        var card = Card(2).Message;
        Fold(card);
        Fold(End(2, Kinds.Interrupted));
        Fold(card);
        var interrupted = views.Open(new("session/s")).Rows.Single(r => r.Receipt != null).Receipt!;
        Assert.Equal("views.ended", interrupted.Outcome.Key);
        Assert.Equal(Kinds.Interrupted, interrupted.Word);
        Assert.Null(interrupted.DecidedAt);
        for (var i = 5; i <= 19; i += 2)
        {
            Fold(Card(i).Message);
            Fold(End(i, Kinds.Interrupted));
        }
        Fold(End(4, attrs: Attrs.None.With("answer", "refuse")));
        Fold(End(102, attrs: Attrs.None.With("answer", "refuse")));
        Assert.Equal("views.declined", views.Open(new("settings")).Rows.Where(r => r.Receipt != null).MaxBy(r => r.Evidence.Seq)!.Receipt!.Outcome.Key);
    }

    [Fact]
    public void The_card_names_only_offered_answers_and_its_action_survives_resolution()
    {
        var card = Permission.Live(new(Card(3), 2, Task.CompletedTask));
        var wildcard = card with { Kind = RuntimeProtocol.Act("publish"), Doors = ["all"] };
        Assert.Equal("publish", wildcard.Action?.Args?["name"]);
        Assert.Equal(["refuse", "always"], card.Choices.Select(c => c.Key));
        Assert.Equal("machine", card.Choices.Last().Args!["scope"]);
        var receipt = card with { Kind = RuntimeProtocol.HandBack, Choices = [] };
        Assert.Null(receipt.Prompt);
        Assert.Equal("door.handBack", receipt.Action.Key);
    }

    [Theory]
    [InlineData("Admitted", "views.allowedOnce", null, null)]
    [InlineData("Denied", "views.denied", null, null)]
    [InlineData("Held", "views.askedAgain", null, null)]
    [InlineData(null, "views.ended", "true", "views.allowedAlways")]
    [InlineData("Admitted", "views.allowedOnce", "false", "views.grantInactive")]
    public void A_receipt_waits_for_the_gate_and_reports_the_rejudged_act_and_recorded_grant(string? verdict, string outcome, string? applied, string? grant)
    {
        var (views, Fold) = Watch();
        views.Open(new("settings"));
        Fold(Card(1).Message);
        Assert.False(views.Changed.IsCompleted);
        var choice = applied is null ? Attrs.None.With("answer", "once") : Attrs.None.With("answer", "always").With("scope", "machine");
        Fold(End(1, attrs: choice));
        var pending = Assert.Single(views.Paint()!.Upsert).Receipt!;
        Assert.Equal((PermissionState.Pending, "views.pending"), (pending.State, pending.Outcome.Key));
        if (verdict is null) Fold(End(101, Kinds.Ended));
        if (applied is not null) Fold(new(ConfigurationService.Grant, "work") { Re = 1, Attrs = Attrs.None.With("grant", "workspaces/w").With("inForce", applied) });
        if (verdict is not null) Fold(End(101, attrs: Attrs.None.With("answer", "once").With("verdict", verdict)));
        var receipt = Assert.Single(views.Paint()!.Upsert).Receipt!;
        Assert.Equal((outcome, applied is null ? null : "machine", "held"), (receipt.Outcome.Key, receipt.Choice?.Args?["scope"], receipt.Card.Input));
        Assert.Equal(verdict switch
        {
            "Admitted" => PermissionState.Allowed,
            "Denied" => PermissionState.Refused,
            "Held" => PermissionState.Pending,
            _ => PermissionState.Ended,
        }, receipt.State);
        Assert.Equal(grant, receipt.Grant?.Key);
        if (grant is not null) Assert.Equal("workspaces/w", receipt.Grant?.Args?["scope"]);
        Fold(new(Kinds.RequestLate, "work") { Re = 101, Body = "7" });
        Assert.Equal(receipt with { Late = 7 }, Assert.Single(views.Paint()!.Upsert).Receipt);
    }

    [Fact]
    public void Home_releases_superseded_entry_text()
    {
        var (views, send) = Watch();
        send(new Requested("s", "builder", new(), "work", "build", null).ToMessage());
        send(new Entered("s", new(1, Entry.Said, "old output")).ToMessage());
        var previous = Latest(views);
        send(new Entered("s", new(2, Entry.Said, "new output")).ToMessage());
        views.Paint();
        GC.Collect();
        Assert.False(previous.TryGetTarget(out _));
        GC.KeepAlive(views);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static WeakReference<string> Latest(ViewService views) =>
        new(views.Open(new("home")).Rows.Single(r => r.Kind == "session").Latest!);

    [Fact]
    public void Only_an_unfamiliar_session_reads_the_record_and_stops_at_the_watch_position()
    {
        var reads = new List<(string Session, long Position)>();
        var record = new List<(long Pos, Stored Message)>();
        var views = new ViewService((id, _, through) =>
        {
            reads.Add((id, through));
            return record.Where(r => r.Pos <= through);
        });
        void Append(long pos, SessionFact fact, bool observed = true)
        {
            var message = new Stored(pos + 1, null, default, fact.ToMessage());
            record.Add((pos, message));
            if (observed) views.Watch.Row(new(message, pos, 0, 0, null, false, default, false));
        }
        Append(1, new Requested("a", "builder", new(), "work", "ask", null));
        Append(2, new Streamed("a", "draft"));
        foreach (var (index, id) in new[] { "b", "c", "d", "e" }.Index()) Append(4 + index, new Requested(id, "reader", new(), "work", "read", null));
        views.Watch.CaughtUp(8);
        Append(10, new Streamed("a", " later"), observed: false);
        views.Open(new("home"));
        Assert.Empty(reads);
        Assert.Equal("draft", views.Open(new("session/a")).Rows.Single(r => r.Kind == "stream").Text);
        views.Open(new("session/a", 200));
        views.Open(new("session/b"));
        views.Watch.Row(new(record[^1].Message, 10, 0, 0, null, false, default, false));
        Assert.Equal("draft later", views.Open(new("session/a")).Rows.Single(r => r.Kind == "stream").Text);
        Assert.Equal([("a", 8L), ("b", 8L)], reads);
        // Only the last few conversations stay folded.
        foreach (var id in new[] { "c", "d", "e" }) views.Open(new("session/" + id));
        Assert.Equal("draft later", views.Open(new("session/a")).Rows.Single(r => r.Kind == "stream").Text);
        Assert.Equal("c", reads[2].Session);
        views.Open(new("session/b"));
        Assert.Equal([("d", 10L), ("e", 10L), ("b", 10L)], reads[3..]);
    }

    [Fact]
    public void Switching_transcripts_rebuilds_late_receipts_and_preserves_untouched_headers()
    {
        var (views, fold) = Watch();
        void Send(SessionFact fact) => fold(fact.ToMessage());
        Send(new Requested("a", "builder", new(), "work", "ask", null));
        Send(new Entered("a", new(1, Entry.Brief, "ask")));
        Send(new RunOpened("a", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("a", 1, 1, 1));
        Send(new Entered("a", new(2, Entry.Message, "first", From: RuntimeProtocol.Person), 1));
        Send(new Entered("a", new(3, Entry.Message, "second", From: RuntimeProtocol.Person), 1));
        Send(new Requested("b", "reader", new(), "work", "read", null));
        var opened = views.Open(new("session/a")).Rows;
        var pending = opened.Single(r => r.Id == "session/a").Queue!;
        Assert.Equal(["status.offered", "status.offered"], pending.Select(q => q.State.Key));
        Assert.All(pending, q => Assert.Equal(q.State, opened.Single(r => r.Evidence.Entry?.N == q.Number).State));
        var header = opened.Single(r => r.Id == "session/b");
        Send(new Unconfirmed("a", 2));
        Assert.Equal("status.unconfirmed", views.Paint()!.Upsert.Single(r => r.Text == "first").State?.Key);
        Assert.DoesNotContain(views.Open(new("session/b")).Rows, r => r.Kind == "entry");
        Send(new TurnEnded("a", 1, 1, null, "yielded"));
        Send(new Deferred("a", 3));
        Send(new Taken("a", 2));
        Send(new Taken("a", 3)); // A contradictory receipt cannot undo the queue.
        var change = views.Paint()!;
        Assert.DoesNotContain(change.Upsert, r => r.Kind == "entry" || r.Id == header.Id);
        var rows = views.Open(new("session/a", 3)).Rows;
        Assert.Same(header, rows.Single(r => r.Id == header.Id));
        Assert.Equal(["status.steered", "status.queued"], rows.Where(r => r.Kind == "entry").Select(r => r.State?.Key));
        Assert.Equal(rows.Single(r => r.Text == "second").State, Assert.Single(rows.Single(r => r.Id == "session/a").Queue!).State);
        Assert.Equal(1, rows.Single(r => r.Text == "first").Evidence.OfferedTo);
        Send(new TurnStarted("a", 1, 2, 3));
        Assert.Equal("status.nextTurn", views.Paint()!.Upsert.Single(r => r.Text == "second").State?.Key);
    }

    [Fact]
    public void Closing_distinguishes_an_unanswered_offer_from_an_undelivered_queued_input()
    {
        var (views, fold) = Watch();
        SessionFact[] facts = [
            new Requested("s", "builder", new(), "work", "build", null),
            new Entered("s", new(1, Entry.Brief, "build")),
            new RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0),
            new TurnStarted("s", 1, 1, 1), new Entered("s", new(2, Entry.Message, "queued", From: RuntimeProtocol.Person)),
            new Entered("s", new(3, Entry.Message, "offered", From: RuntimeProtocol.Person), 1), new TurnEnded("s", 1, 1, null, "yielded"),
            new RunClosed("s", 1, "finished", RunCause.Runtime), new Closed("s", "built"), new Became("s", SessionState.Done),
        ];
        foreach (var fact in facts) fold(fact.ToMessage());
        var rows = views.Open(new("session/s")).Rows;
        Assert.Equal([("build", "status.taken"), ("offered", "status.unconfirmed"), ("queued", "status.notDelivered")],
            rows.Where(r => r.Kind == "entry").Select(r => (r.Text!, r.State!.Key)).Order());
        Assert.Empty(rows.Single(r => r.Kind == "session").Queue!);
    }

    [Fact]
    public void Home_shows_the_writers_final_report_even_after_close_without_opening_its_transcript()
    {
        var (views, fold) = Watch();
        void Send(SessionFact fact) => fold(fact.ToMessage());
        Send(new Requested("s", "writer", new(), "room", "draft", new("p", "requested", "high")));
        Send(new Entered("s", new(1, Entry.Brief, "draft")));
        Send(new RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0) { Site = "hill" });
        Send(new TurnStarted("s", 1, 1, 1));
        Send(new TurnEnded("s", 1, 1, new(1, "p", null, "previous", "low"), "yielded"));
        Send(new Entered("s", new(2, Entry.Message, "later", From: RuntimeProtocol.Person)));
        Send(new TurnStarted("s", 1, 2, 2));
        Send(new TurnEnded("s", 1, 2, new(2, "p", null, "actual", null), "yielded"));
        Send(new RunClosed("s", 1, "finished", RunCause.Runtime));
        Send(new Closed("s", "announcement"));
        Send(new Became("s", SessionState.Done));
        var evidence = views.Open(new("home")).Rows.Single(r => r.Id == "session/s").Evidence;
        Assert.Equal("hill", evidence.LastSite);
        var report = evidence.Ran;
        Assert.Equal("actual", report?.Model);
        Assert.Null(report!.Effort);
    }

    [Fact]
    public void The_run_shows_its_models_fill_through_close_and_replay()
    {
        var (views, fold) = Watch();
        void Send(SessionFact fact) => fold(fact.ToMessage());
        Send(new Requested("s", "builder", new(), "work", "build", null));
        Send(new Entered("s", new(1, Entry.Brief, "build")));
        Send(new RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0));
        Send(new TurnStarted("s", 1, 1, 1));
        Send(new TurnRan("s", 1, 1, new(1, "p", null, "first", null)));
        views.Open(new("session/s"));
        var fill = new Filled("s", 1, new(1, 20, 100, "second"));
        Send(fill);
        Assert.Null(views.Open(new("session/s")).Rows.Single(r => r.Kind == "run").Evidence.Fill);
        Send(new TurnRan("s", 1, 1, new(1, "p", null, "second", null)));
        Assert.Equal("second", views.Paint()!.Upsert.Single(r => r.Kind == "run").Evidence.Fill?.Live.Model);
        Send(new Filled("s", 1, new(1, 40, 200, "first")));
        Send(new TurnEnded("s", 1, 1, null, "yielded"));
        Send(new RunClosed("s", 1, "park", RunCause.Runtime));
        Assert.Equal(fill.Live.Tokens, views.Paint()!.Upsert.Single(r => r.Kind == "run").Evidence.Fill?.Live.Tokens);
        views.Open(new("home"));
        Assert.Equal(fill.Live.Tokens, views.Open(new("session/s")).Rows.Single(r => r.Kind == "run").Evidence.Fill?.Live.Tokens);
    }

    [Fact]
    public void Only_protocol_reasons_get_catalogue_words()
    {
        var (views, fold) = Watch();
        SessionFact[] facts = [
            new Requested("s", "builder", new(), "work", "build", null),
            new Entered("s", new(1, Entry.Brief, "build")),
            new RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0),
            new TurnStarted("s", 1, 1, 1), new TurnEnded("s", 1, 1, null, "yielded"),
            new RunClosed("s", 1, "stop", RunCause.Death),
        ];
        foreach (var fact in facts) fold(fact.ToMessage());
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
    public void The_session_row_offers_the_accepted_verbs_with_Interrupt_only_beside_Send()
    {
        var (views, fold) = Watch();
        var act = new ActId(1, 1, "return");
        (string Name, Verb Verb)[] presses = [
            ("send", new Verb.Say("wake", RuntimeProtocol.Person)), ("interrupt", new Verb.Interrupt()), ("stop", new Verb.Stop()), ("resume", new Verb.Resume()),
            ("move", new Verb.Move(new Cast())), ("compact", new Verb.Compact()),
        ];
        SessionFact[] facts = [
            new Requested("s", "builder", new(), "/work/s", "build", null),
            .. Enum.GetValues<SessionState>().Select(state => new Became("s", state)),
            new RunOpening("s", 1, 1, "first"),
            new Became("s", SessionState.WaitingOnPerson), new Waiting("s", null, null, true, 1, default),
            new RunWaiting("s", 1),
            new Entered("s", new(1, Entry.Message, "wake", From: RuntimeProtocol.Person)), new Became("s", SessionState.Starting),
            new RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0),
            new TurnStarted("s", 1, 1, 1), new Became("s", SessionState.Working),
            new ActIntended("s", act, ActClass.Door, Session.HandBack, "done", Catch.Decided), new Became("s", SessionState.Acting),
            new ActEnded("s", act, ActEnd.Done, new(2, Entry.ActResult, "ok")), new TurnEnded("s", 1, 1, null, "yielded"),
            new Requested("t", "builder", new(), "/work/t", "build", null),
            new ActIntended("t", act, ActClass.Door, "inspect", "read", Catch.Decided), new Became("t", SessionState.Stopped),
            new ActEnded("t", act, ActEnd.Done, new(1, Entry.ActResult, "ok")),
        ];
        var table = new SessionTable(StringComparer.Ordinal);
        foreach (var (index, fact) in facts.Index())
        {
            var seq = index + 1;
            fold(fact.ToMessage());
            table = table.Fold(fact, seq);
            var session = table.Sessions[fact.Session];
            var row = views.Open(new("home")).Rows.Single(r => r.Id == $"session/{session.Id}");
            if (fact is Waiting)
            {
                var history = views.Open(new("session/s")).Rows.Single(r => r.Kind == "limit");
                Assert.Equal("views.probeAt", history.AttemptAt?.Key);
                Assert.Equal(history.AttemptAt, row.AttemptAt);
                Assert.NotNull(row.Limit);
            }
            if (fact is RunWaiting)
            {
                Assert.Equal("state.waiting-for-exit", row.Detail?.Key);
                Assert.Null(row.Until);
                Assert.Null(row.Limit);
                Assert.NotNull(row.Evidence.Waiting);
            }
            if (fact is Entered)
            {
                Assert.Null(row.Limit);
                Assert.Equal("wake", Assert.Single(row.Queue!).Text);
            }
            // Whether the cast a move names can go on is only known once it is asked.
            var accepted = presses.Where(p => p.Verb is Verb.Move ? Machine.Refusal(session, p.Verb) is null
                : !Machine.On(session, p.Verb, p.Verb).Then.Any(a => a is Do.Refuse)).Select(p => p.Name).ToHashSet();
            if (!accepted.Contains("send")) accepted.Remove("interrupt");
            // Work can be handed out from a direct conversation for as long as its answer can come back there.
            if (session.State is not (SessionState.Done or SessionState.Failed)) accepted.Add("split");
            Assert.Equal(accepted.Order(), row.Acts.Order());
        }
    }

    // It is housekeeping of the conversation, so it stands as one line, and neither the question nor what is read and unread moves with it.
    [Fact]
    public void Room_the_person_asked_for_is_one_line_from_the_ask_to_what_came_of_it_and_leaves_the_question_standing()
    {
        var (views, fold) = Watch();
        void Send(params SessionFact[] facts) { foreach (var fact in facts) fold(fact.ToMessage()); }
        Row Session() => views.Open(new("home")).Rows.Single(r => r.Id == "session/s");
        (Row Last, IReadOnlyList<string> Lines) Talk()
        {
            var rows = views.Open(new("session/s")).Rows;
            var lines = rows.Single(r => r.Id == "place/session/s").Children;
            return (rows.Single(r => r.Id == lines[^1]), lines);
        }
        var full = new Pressure(9000, 0, 100, null);
        Send(new Requested("s", "builder", new(), "work", "build", null) { Task = "7" }, new Entered("s", new(1, Entry.Brief, "build")),
            new RunOpened("s", 1, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0), new TurnStarted("s", 1, 1, 1), new Became("s", SessionState.Working),
            new CompactAsked("s"));
        Assert.Equal(CompactionStage.Turn, Session().Compaction!.Stage);
        Send(new Entered("s", new(2, Entry.Said, "Red or blue?")), new TurnEnded("s", 1, 1, new(1, "p", null, "worker", null), "yielded"),
            new Became("s", SessionState.Starting), new RunClosed("s", 1, "summary", RunCause.Runtime),
            new RunOpened("s", 2, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0) { Summary = full },
            new Entered("s", new(3, Entry.Summarise, "sum up")), new TurnStarted("s", 2, 2, 3), new Became("s", SessionState.Working));
        var (running, reply) = (Session(), Session().Navigation!.Completed);
        Assert.Equal((CompactionStage.Running, "views.compact.running"), (running.Compaction!.Stage, running.Detail!.Key));
        Send(new Entered("s", new(4, Entry.Summary, "short")), new TurnEnded("s", 2, 2, new(2, "p", null, "summariser", null), "yielded"),
            new Trimmed("s", 2, 2, "summary", full, [new(2, 2, 4)]), new CompactEnded("s", 9000, 40) { Window = 10_000 },
            new Became("s", SessionState.Starting), new RunClosed("s", 2, "work", RunCause.Runtime),
            new RunOpened("s", 3, new("p"), null, Opening.Cold, Seeding.Native, [], 100, 0), new Became("s", SessionState.WaitingOnPerson));
        var rest = Session();
        Assert.Equal((CompactionStage.Done, 9000L, 40L, 10_000), (rest.Compaction!.Stage, rest.Compaction.Before!.Value, rest.Compaction.After!.Value, rest.Compaction.Window!.Value));
        Assert.Equal(("Red or blue?", reply, "worker"), (rest.Question, rest.Navigation!.Completed, rest.Evidence.Ran!.Model));
        Assert.Equal("Red or blue?", rest.Latest);
        Assert.Equal("p · worker", rest.Who);
        var (line, lines) = Talk();
        Assert.Equal(("compaction", "views.compact.done", rest.Compaction), (line.Kind, line.Words.Key, line.Compaction));
        Assert.NotNull(line.Evidence.Trim);
        Assert.Equal(["session/s/run/2", "session/s/run/3", "session/s/turn/2"], line.Children.Where(c => !c.Contains("/entry/")).Order());
        Send(new Entered("s", new(5, Entry.Message, "Red.", From: RuntimeProtocol.Person)), new TurnStarted("s", 3, 3, 5), new Became("s", SessionState.Working));
        var (next, after) = Talk();
        Assert.Equal(("turn", lines.Count + 2), (next.Kind, after.Count));
        Send(new TurnEnded("s", 3, 3, null, "yielded"));
        Assert.Null(Session().Compaction);
    }

    [Fact]
    public async Task The_page_keeps_conversation_evidence_after_a_trim_and_the_list_includes_other_sessions()
    {
        using var store = new SqliteStore(":memory:");
        var clock = new FakeClock();
        await using var kernel = Microkernel.Open(store, clock, Host.Wiring.Core.Charter, FakeClock.Retry, FakeClock.Lease);
        await using var runtime = kernel.Attach(kernel.Members[2]);
        await using var window = kernel.Attach(kernel.Members[3]);
        var views = new ViewService(store.Broadcasts, clock);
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
            new TurnRan("a", 1, 1, new(1, "provider", null, "actual", "high")),
            new Used("a", 1, 1, new(1, 100, 20)),
            new ActIntended("a", act, ActClass.Other, null, "input", Catch.Seen),
            new ActEnded("a", act, ActEnd.Done, new(2, Entry.ActResult, "result", "kept") { Blob = "digest" }),
            new Entered("a", new(3, Entry.Thought, "thinking")),
            new Entered("a", new(4, Entry.Message, "next", From: RuntimeProtocol.Person), 1), new Deferred("a", 4),
            new Trimmed("a", 1, 1, "thoughts", new(90, 0, 80, null), [new(3, 3)]),
            new Trimmed("a", 1, 1, "heads", new(90, 0, 80, null), [new(2, 2, 5)], Head: 3, Cast: ask, Ran: new(1, "provider", null, "trim", null)),
            new Deferred("a", 5), // Exercise a pending number with no transcript row.
            new Requested("b", "reviewer", new(), "other", "review", null),
        ];
        foreach (var fact in facts) await runtime.SendAdmittedAsync(fact.ToMessage()).WaitAsync(Patience.Token);
        Assert.Throws<InvalidOperationException>(() => views.Open(new("home")));
        views.Watch.CaughtUp(await Rig.Replay(window, views.Watch.Kinds, views.Watch.Row));

        var rows = views.Open(new("session/a")).Rows;
        Row Only(string kind) => Assert.Single(rows, r => r.Kind == kind);
        Assert.Equal(["sessions", "place/session/a"], Only("shell").Children);
        Assert.Equal(["session/b", "session/a"], Only("list").Children);
        Assert.Equal(SessionSection.Active, rows.Single(r => r.Id == "session/a").Section);
        Assert.Equal("保留 {brief}", rows.Single(r => r.Id == "session/a").Text);
        Assert.Equal("views.state.Working", rows.Single(r => r.Id == "session/a").Detail?.Key);
        Assert.Equal(["first", "retry"], Only("run").Evidence.Launches);
        Assert.Null(Only("run").Wait);
        Assert.True(Only("run").Evidence.Opening!.Pinned);
        var trim = rows.Single(r => r.Evidence.Trim?.Step == "heads").Evidence;
        Assert.Equal((ask, "trim"), (trim.Requested, trim.Ran?.Model));
        var turn = Only("turn").Evidence;
        Assert.Equal((ask, "actual", "high", 20L), (turn.Requested, turn.Ran!.Model, turn.Ran.Effort, turn.Usage!.Output));
        var report = Only("turn").Detail!;
        Assert.Equal(("views.ran", turn.Ran.Model, turn.Ran.Effort), (report.Key, report.Args!["model"], report.Args["effort"]));
        var detail = views.Inspect("session/a", new(Only("act").Id, Mode: "act"))!.Reply!.Act!;
        Assert.Equal(("input", "result", Only("act").Evidence.Seq), (detail.Input, detail.Output, detail.Kept));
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
        string[] did = ["changed", "read", "searched", "ran", "web", "delegated", "used", "planned", "thought", "unreadable", "failed"];
        Type[] statuses = [typeof(Opening), typeof(RunCause), typeof(InterruptSource), typeof(ActClass), typeof(Catch), typeof(ActEnd), typeof(LimitStep)];
        var keys = rows.Select(r => r.Words.Key).Concat(Enum.GetNames<SessionState>().Select(s => $"views.state.{s}"))
            .Concat(statuses.SelectMany(Enum.GetNames).Select(s => $"status.{JsonNamingPolicy.CamelCase.ConvertName(s)}"))
            .Concat(Enum.GetNames<Deed>().Select(d => $"act.{JsonNamingPolicy.CamelCase.ConvertName(d)}")).Concat(did.SelectMany(d => new[] { $"did.{d}", $"did.{d}.one" }));
        foreach (var language in new[] { "en", "zh-Hans" })
        {
            var file = Path.Combine(AppContext.BaseDirectory, "locales", $"{language}.json");
            var catalogue = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))!;
            Assert.All(keys.Concat(["views.replaying", "views.restarting", "views.quitting"]), key => Assert.NotEmpty(catalogue[key]));
        }
    }
}
