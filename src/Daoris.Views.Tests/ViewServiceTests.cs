using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

/// <summary>The service over rows a fake unit publishes: what Compose chooses for Home and the shell, and the one press Views answers itself.</summary>
public class ViewServiceTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    sealed class Clock(DateTimeOffset now) : IClock { public DateTimeOffset Now { get; set; } = now; }

    sealed class Unit(params Row[] rows) : IRowSource
    {
        public string Kind => "line";
        public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            foreach (var row in rows) yield return new Upserted(row);
            await Task.Delay(Timeout.Infinite, ct);
        }
        public Task<Answer> PressAsync(Press press, CancellationToken ct) => throw new NotSupportedException();
    }

    static Row Line(string id, RowState state, int minutes) =>
        new(id, "line", 1, Text.Written(id), null, state, null, Noon.AddMinutes(minutes), null, [], new Evidence("read", Noon, null), [], Shape.Line, id["line/".Length..]);

    static string Scratch()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "daoris.json"))) root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("no repository root above the tests");
        return Path.Combine(root, "_fixtures", "views-service", Guid.NewGuid().ToString("N")[..8]);
    }

    static async Task<ViewService> Started(Clock clock, params Row[] rows)
    {
        var service = new ViewService(new FakePermits(), [new Unit(rows)], Scratch(), clock, _ => { }, Lexicon.Of([typeof(ViewService).Assembly]));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var next = service.Changed();   // taken before the rows are read, so a row that arrives during the read is not missed
            if (service.Compose("home", DateTimeOffset.MinValue, 50).ContainsKey(rows[^1].Id)) return service;
            await next.WaitAsync(deadline.Token);
        }
    }

    /// <summary>A unit whose first build throws (a locked file) and whose second gives its row.</summary>
    sealed class Flaky(Row row) : IRowSource
    {
        int tries;
        public string Kind => "accounts";
        public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            if (Interlocked.Increment(ref tries) == 1) throw new IOException("accounts.json is locked");
            yield return new Upserted(row);
            yield return new Settled();
            await Task.Delay(Timeout.Infinite, ct);
        }
        public Task<Answer> PressAsync(Press press, CancellationToken ct) => throw new NotSupportedException();
    }

    /// <summary>A source that fails its first build a given number of times, then stands with no rows.</summary>
    sealed class Failing(int times) : IRowSource
    {
        int tries;
        public string Kind => "accounts";
        public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            if (Interlocked.Increment(ref tries) <= times) throw new IOException("accounts.json is locked");
            yield return new Settled();
            await Task.Delay(Timeout.Infinite, ct);
        }
        public Task<Answer> PressAsync(Press press, CancellationToken ct) => throw new NotSupportedException();
    }

    [Fact]
    public async Task A_source_that_keeps_failing_waits_longer_each_time_and_one_that_stands_with_no_rows_clears_its_failed_row()
    {
        var pauses = new List<int>();
        using var service = new ViewService(new FakePermits(), [new Failing(3)], Scratch(), new Clock(Noon), _ => { }, Lexicon.Of([typeof(ViewService).Assembly]),
            (failures, _) => { lock (pauses) pauses.Add(failures); return Task.CompletedTask; });
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var next = service.Changed();
            var rows = service.Compose("home", DateTimeOffset.MinValue, 50);
            if (rows["shell/failed"].Children.Count == 0 && pauses.Count == 3) break;   // up: its snapshot is whole, with no rows to say so
            await next.WaitAsync(deadline.Token);
        }
        Assert.Equal([1, 2, 3], pauses);   // the count is reset only by a snapshot that stands, never by a timer
    }

    [Fact]
    public async Task A_source_that_fails_its_first_build_shows_a_row_that_it_is_retried_and_the_row_goes_when_it_recovers_with_its_rows()
    {
        var again = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var row = Line("line/x", RowState.Working, 1);
        using var service = new ViewService(new FakePermits(), [new Flaky(row)], Scratch(), new Clock(Noon), _ => { }, Lexicon.Of([typeof(ViewService).Assembly]), (_, ct) => again.Task.WaitAsync(ct));
        async Task<Dictionary<string, Row>> Until(Func<Dictionary<string, Row>, bool> shown)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while (true)
            {
                var next = service.Changed();
                var rows = service.Compose("home", DateTimeOffset.MinValue, 50);
                if (shown(rows)) return rows;
                await next.WaitAsync(deadline.Token);
            }
        }

        var failing = await Until(rows => rows["shell/failed"].Children.Count == 1);
        var said = failing[failing["shell/failed"].Children[0]];
        Assert.Equal(("views.failed", RowState.Waiting), (said.Title.Words!.Key, said.State));
        Assert.DoesNotContain("line/x", failing.Keys);

        again.SetResult();
        var recovered = await Until(rows => rows.ContainsKey("line/x") && rows["shell/failed"].Children.Count == 0);
        Assert.Contains("line/x", recovered.Keys);
    }

    [Fact]
    public async Task The_status_bar_says_each_fact_once_what_works_what_waits_on_the_machine_and_how_many_accounts_are_ready_and_the_waiting_item_is_there_only_while_something_waits()
    {
        Row Machine(long running, long waiting) => new Row("machine", "machine", 1, Text.Written("m"), null, waiting > 0 ? RowState.Waiting : RowState.Working, null, Noon, null, [], new Evidence("measured", Noon, null), [], Shape.Region)
            { Figures = new Dictionary<string, long> { ["running"] = running, ["waiting"] = waiting } };
        Row Account(string id, RowState state) => Line("line/x", state, 0) with { Id = id, Kind = "account", Shape = Shape.Account, Subject = null };
        using var service = await Started(new Clock(Noon), Machine(2, 1), Account("acct-a", RowState.Idle), Account("acct-b", RowState.NeedsYou), Line("line/z", RowState.Working, 1));

        var rows = service.Compose("home", service.Since, 50);

        Assert.Equal(["status/working", "status/queued", "status/accounts"], rows["place/shell"].Children.Where(id => id.StartsWith("status/", StringComparison.Ordinal)));   // the machine's running count is not said beside the sessions' own
        Assert.Equal(("views.status.working", "1"), (rows["status/working"].Title.Words!.Key, rows["status/working"].Title.Words!.Args!["count"]));
        Assert.Equal(("views.status.queued", "1", RowState.Waiting, "home"), (rows["status/queued"].Title.Words!.Key, rows["status/queued"].Title.Words!.Args!["count"], rows["status/queued"].State, rows["status/queued"].Opens));
        var accounts = rows["status/accounts"];
        Assert.Equal(("views.status.accounts", "1", "2", "settings/accounts"), (accounts.Title.Words!.Key, accounts.Title.Words!.Args!["ready"], accounts.Title.Words.Args["total"], accounts.Opens));
    }

    [Fact]
    public async Task The_status_bar_names_the_open_sessions_role_repository_and_account_by_the_fields_it_has_and_always_says_the_tier_or_that_none_was_reported()
    {
        Row Session(string key, string repository) => Line($"line/{key}", RowState.Working, 0) with { Detail = repository.Length == 0 ? null : Text.Written(repository), Children = [$"part/{key}"] };
        Row Part(string key, Words detail) => Line("line/x", RowState.Idle, 0) with { Id = $"part/{key}", Kind = "part", Detail = new Text(detail, null), Subject = null };
        var role = new Dictionary<string, Words> { ["actor"] = new("lines.actor.builder") };
        using var service = await Started(new Clock(Noon), Session("a", "atlas"), Part("a", new Words("lines.part.running", new Dictionary<string, string> { ["account"] = "Claude Code 1", ["tier"] = "opus" }, role)),
            Session("b", ""), Part("b", new Words("lines.part.running", new Dictionary<string, string> { ["account"] = "Claude Code 2" })), Line("line/z", RowState.Working, 1));

        string[] Said(string place) { var rows = service.Compose(place, service.Since, 50); return [.. rows["place/shell"].Children.Where(id => id.StartsWith("status/", StringComparison.Ordinal) && rows[id].Class == "right").Select(id => $"{id}={rows[id].Title.Authored ?? rows[id].Title.Words!.Key}")]; }

        Assert.Equal(["status/role=lines.actor.builder", "status/repository=atlas", "status/account=Claude Code 1", "status/tier=views.status.tier"], Said("session/a"));
        Assert.Equal(["status/account=Claude Code 2", "status/tier=views.status.tier.untold"], Said("session/b"));   // no empty field and no placeholder; the tier says it was not reported
    }

    [Fact]
    public async Task A_section_sends_how_many_it_holds_as_an_argument_of_its_title_with_its_lead_apart_and_an_empty_one_says_so()
    {
        var clock = new Clock(Noon);
        Row Of(string id, string kind) => new(id, kind, 1, Text.Written(id), null, RowState.Idle, null, null, null, [], new Evidence("read", Noon, null), [], kind == "composer" ? Shape.Form : Shape.Account);
        using var service = await Started(clock, Of("acct-a", "account"), Of("acct-b", "account"), Of("composer/account", "composer"), Line("line/z", RowState.Working, 1));   // the last, which Home shows, tells that every row has arrived

        var rows = service.Compose("settings/repositories", service.Since, 50);

        var accounts = service.Compose("settings/accounts", service.Since, 50)["section/settings-accounts"];
        Assert.Equal("2", accounts.Title.Words!.Args!["count"]);   // two accounts, though the section's children are three with the composer
        Assert.Equal(["acct-a", "acct-b", "composer/account"], accounts.Children);   // the providers' lead stands after the members of a section that draws it beside them
        Assert.Equal("beside", accounts.Class);
        Assert.Null(rows["section/repositories"].Title.Words!.Args);   // a section holding none states no count (what waits on root is the strip's one count)
        Assert.Equal("views.section.empty", rows["section/repositories"].Detail!.Words!.Key);
        Assert.Null(accounts.Detail);
        var link = service.Compose("settings/accounts", service.Since, 50)["side/settings/accounts"];   // the Settings side links to its pages: it states no count and holds no rows
        Assert.Equal(("settings/accounts", null, 0), (link.Opens, link.Title.Words!.Args?.GetValueOrDefault("count"), link.Children.Count));
    }

    [Fact]
    public async Task The_accounts_section_and_the_provider_list_are_marked_as_filtered_only_where_each_is_long_enough_so_the_page_counts_nothing()
    {
        Row Of(string id, string kind, Shape shape, params string[] children) =>
            new(id, kind, 1, Text.Written(id), null, RowState.Idle, null, null, null, [], new Evidence("read", Noon, null), children, shape);
        string[] Ids(string prefix, int n) => [.. Enumerable.Range(0, n).Select(i => $"{prefix}-{i}")];
        async Task<IReadOnlyDictionary<string, Row>> Page(int accounts, int providers)
        {
            var rows = new List<Row>([.. Ids("acct", accounts).Select(id => Of(id, "account", Shape.Account)), .. Ids("provider", providers).Select(id => Of(id, "provider", Shape.Line)),
                Of("composer/account", "composer", Shape.Providers, Ids("provider", providers)), Line("line/z", RowState.Working, 1)]);
            using var service = await Started(new Clock(Noon), [.. rows]);
            return service.Compose("settings/accounts", service.Since, 50);
        }

        var few = await Page(3, 6);
        var many = await Page(4, 7);

        Assert.Equal(("beside", null), (few["section/settings-accounts"].Class, few["composer/account"].Class));
        Assert.Equal(("beside filter", "filter"), (many["section/settings-accounts"].Class, many["composer/account"].Class));
        Assert.All(new[] { few, many }, page => Assert.Equal("composer/account", page["section/settings-accounts"].Children[^1]));   // marked or not, the providers stand after the accounts
    }

    [Fact]
    public async Task Home_and_the_shell_say_what_they_hold_in_rows_the_page_only_draws()
    {
        var clock = new Clock(Noon);
        using var service = await Started(clock, Line("line/a", RowState.NeedsYou, 1), Line("line/b", RowState.Working, 2));

        var rows = service.Compose("home", service.Since, 50);

        var waits = rows["strip/waiting"];   // the title strip's count opens the oldest thing that waits (the line a); the title strip's count is the one count in the window: Home's activity and the status bar no longer wear it
        Assert.Equal((Shape.Status, RowState.NeedsYou, "session/a", "1", "1"), (waits.Shape, waits.State, waits.Opens, waits.Title.Words!.Args!["count"], waits.Detail!.Words!.Args!["count"]));
        Assert.DoesNotContain("status/waiting", rows["place/shell"].Children);
        Assert.Equal(RowState.NeedsYou, rows["section/waiting"].State);
        Assert.Equal((Shape.Entry, "session/a"), (rows["need/line/a"].Shape, rows["need/line/a"].Opens));   // Home draws what waits on root as a line that opens its session
        Assert.Equal(Shape.Line, rows["line/b"].Shape);
        Assert.Equal(Shape.Line, service.Compose("session/a", service.Since, 50)["line/a"].Shape);   // and the line's own place draws the line as it is
        Assert.Equal(("home", "home"), (rows["place/home"].Subject, service.Compose("session/a", service.Since, 50)["place/session/a"].Subject));   // a place says which activity it belongs to
    }

    [Fact]
    public async Task The_sidebar_head_and_foot_are_rows_of_the_shell_and_no_activity_bar_is_left()
    {
        using var service = await Started(new Clock(Noon), Line("line/a", RowState.NeedsYou, 1), Line("line/b", RowState.Working, 2));
        using var quiet = await Started(new Clock(Noon), Line("line/b", RowState.Working, 1));
        var rows = service.Compose("home", service.Since, 50);

        Assert.Contains("shell/nav", rows["place/shell"].Children);
        Assert.Equal(["nav/new", "nav/home", "nav/you"], rows["shell/nav"].Children);   // the head: New session, Home; the foot: you. The Studio is no door.
        Assert.DoesNotContain("nav/studio", rows.Keys);
        Assert.Equal(["home", "home", "settings"], rows["shell/nav"].Children.Select(c => rows[c].Opens));
        Assert.Equal(["head", "head", "foot"],rows["shell/nav"].Children.Select(c => rows[c].Class));
        Assert.Equal(rows["strip/waiting"].Detail!.Words!.Args!["count"], rows["nav/home"].Detail!.Words!.Args!["count"]);   // one figure in both slots
        Assert.Null(quiet.Compose("home", quiet.Since, 50)["nav/home"].Detail);   // nothing waits: no count, not a zero
        Assert.DoesNotContain(rows.Keys, id => id.StartsWith("activity/", StringComparison.Ordinal));
        Assert.DoesNotContain("Activity", Enum.GetNames<Shape>());
    }

    [Fact]
    public async Task The_title_strip_says_where_root_is_and_offers_both_toggles_on_every_place()
    {
        var clock = new Clock(Noon);
        using var service = await Started(clock, Line("line/a", RowState.Working, 1));

        var home = service.Compose("home", service.Since, 50);
        var session = service.Compose("session/a", service.Since, 50);

        Assert.Contains("shell/strip", home["place/shell"].Children);
        Assert.Equal(["strip/waiting", "strip/side", "strip/rail"], home["shell/strip"].Children);   // the rail stands on every place, Home included
        Assert.Equal(["strip/waiting", "strip/side", "strip/rail"], session["shell/strip"].Children);
        Assert.DoesNotContain("strip/title", home.Keys);   // the title is the bar's alone: the command centre says what its key does
        Assert.Equal((RowState.Idle, "views.strip.nothing", null), (home["strip/waiting"].State, home["strip/waiting"].Title.Words!.Key, home["strip/waiting"].Detail));
    }

    sealed class Queue(string kind, params Row[] rows) : IRowSource
    {
        public string? Pressed;
        public System.Text.Json.JsonElement? Said;
        public string Kind => kind;
        public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            foreach (var row in rows) yield return new Upserted(row);
            await Task.Delay(Timeout.Infinite, ct);
        }
        public Task<Answer> PressAsync(Press press, CancellationToken ct) { (Pressed, Said) = (press.RowId, press.Payload); return Task.FromResult(new Answer(rows[^1], null)); }
    }

    [Fact]
    public async Task A_press_needs_operate_the_refusal_names_the_act_and_a_rule_gives_it_to_a_role()
    {
        var (gate, clock) = (new FakePermits(), new Clock(Noon));
        using var service = new ViewService(gate, [], Scratch(), clock, _ => { }, Lexicon.Of([typeof(ViewService).Assembly]));
        var actors = new Actors(Scratch(), clock);
        var helper = actors.Mint(ActorKind.Agent, null, new ActorScope("assistant"));
        var press = new Press("word/a/1", "remove", null);
        var refused = (await service.PressAsync(helper, press, CancellationToken.None)).Refusal!;
        Assert.Equal(("views.refused.permission", Acts.Operate), (refused.Key, refused.Args!["act"]));
        Assert.Equal("views.refused.permission", (await service.PressAsync(Actor.Anonymous, press, CancellationToken.None)).Refusal!.Key);
        gate.Give(helper, Acts.Operate);
        Assert.Equal("views.refused.row", (await service.PressAsync(helper, press, CancellationToken.None)).Refusal?.Key);
    }

    [Fact]
    public async Task Her_words_carry_the_place_the_window_shows_as_Views_recorded_it_whatever_the_press_said()
    {
        var clock = new Clock(Noon);
        var composer = Line("composer/desk", RowState.Idle, 0) with { Kind = "composer", Shape = Shape.Form };
        var unit = new Queue("composer", composer);
        using var service = new ViewService(new FakePermits(), [unit], Scratch(), clock, _ => { }, Lexicon.Of([typeof(ViewService).Assembly]));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var next = service.Changed();
            if (service.Compose("home", DateTimeOffset.MinValue, 50).ContainsKey("composer/desk")) break;
            await next.WaitAsync(deadline.Token);
        }
        service.Viewing("repository/orchard");

        await service.PressAsync(new Actors(Scratch(), clock).Root, new Press("composer/desk", "say", System.Text.Json.JsonSerializer.SerializeToElement(new { words = "hi", place = "elsewhere" })), CancellationToken.None);

        Assert.Equal(("hi", "repository/orchard"), (unit.Said!.Value.GetProperty("words").GetString(), unit.Said.Value.GetProperty("place").GetString()));
    }

    [Fact]
    public async Task Words_sent_from_the_ask_composer_with_no_repository_picked_reach_the_assistant_with_the_place_in_view_and_with_one_picked_go_to_the_composer()
    {
        var clock = new Clock(Noon);
        var desk = new Queue("desk", Line("composer/desk", RowState.Idle, 0) with { Kind = "composer", Shape = Shape.Form });
        var ask = new Queue("ask", Line("composer/ask", RowState.Idle, 0) with { Kind = "composer", Shape = Shape.Form });
        using var service = new ViewService(new FakePermits(), [desk, ask], Scratch(), clock, _ => { }, Lexicon.Of([typeof(ViewService).Assembly]));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var next = service.Changed();
            var rows = service.Compose("home", DateTimeOffset.MinValue, 50);
            if (rows.ContainsKey("composer/desk") && rows.ContainsKey("composer/ask")) break;
            await next.WaitAsync(deadline.Token);
        }
        service.Viewing("repository/orchard");
        var root = new Actors(Scratch(), clock).Root;

        await service.PressAsync(root, new Press("composer/ask", "ask", System.Text.Json.JsonSerializer.SerializeToElement(new { words = "tidy up" })), CancellationToken.None);
        Assert.Equal(("tidy up", "repository/orchard", null), (desk.Said!.Value.GetProperty("words").GetString(), desk.Said.Value.GetProperty("place").GetString(), ask.Pressed));

        await service.PressAsync(root, new Press("composer/ask", "ask", System.Text.Json.JsonSerializer.SerializeToElement(new { words = "build it", repo = "repository/r" })), CancellationToken.None);
        Assert.Equal(("composer/ask", "tidy up"), (ask.Pressed, desk.Said.Value.GetProperty("words").GetString()));   // a pick is the composer's own, the assistant heard nothing more
    }

    [Fact]
    public async Task A_press_on_a_row_goes_to_the_unit_that_published_it_whatever_its_kind()
    {
        var clock = new Clock(Noon);
        var word = Line("word/a/1", RowState.Waiting, 1) with { Kind = "word", Subject = "a" };
        var unit = new Queue("line", Line("line/a", RowState.Working, 0), word);
        var other = new Queue("word");   // a unit named for the row's kind that never published it
        using var service = new ViewService(new FakePermits(), [other, unit], Scratch(), clock, _ => { }, Lexicon.Of([typeof(ViewService).Assembly]));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var next = service.Changed();   // taken before the rows are read, so a row that arrives during the read is not missed
            if (service.Compose("session/a", DateTimeOffset.MinValue, 50).ContainsKey("word/a/1")) break;
            await next.WaitAsync(deadline.Token);
        }

        var answer = await service.PressAsync(new Actors(Scratch(), clock).Root, new Press("word/a/1", "remove", null), CancellationToken.None);

        Assert.Equal("word/a/1", unit.Pressed);
        Assert.NotNull(answer.Row);
    }

    [Fact]
    public async Task Pressing_Caught_up_empties_Finished_since_you_left_and_keeps_it_empty()
    {
        var clock = new Clock(Noon);
        using var service = await Started(clock, Line("line/c", RowState.Done, -10), Line("line/d", RowState.Failed, -20));
        Assert.Equal(["line/c", "line/d"], service.Compose("home", service.Since, 50)[HomePlace.Finished].Children);
        clock.Now = Noon.AddMinutes(1);

        var answer = await service.PressAsync(new Actors(Scratch(), clock).Root, new Press(HomePlace.Finished, HomePlace.CaughtUpVerb, null), CancellationToken.None);

        Assert.NotNull(answer.Row);
        Assert.DoesNotContain(HomePlace.Finished, service.Compose("home", service.Since, 50).Keys);   // the band stands only while it holds something
        Assert.Equal(["line/c", "line/d"], service.Compose("home", service.Since, 50)["side/earlier"].Children);   // they are earlier now
    }

    [Fact]
    public void Words_are_said_in_one_pass_so_a_value_that_looks_like_a_place_is_never_filled_and_a_part_is_said_in_the_readers_language()
    {
        var lexicon = Lexicon.Of([typeof(ViewService).Assembly, typeof(Actor).Assembly]);
        var tricky = new Words("actor.holder", new Dictionary<string, string> { ["role"] = "{agent}", ["agent"] = "x" });
        var part = new Words("actor.agent", null, new Dictionary<string, Words> { ["role"] = new("role.builder"), ["agent"] = new("actor.holder", new Dictionary<string, string> { ["agent"] = "x" }, new Dictionary<string, Words> { ["role"] = new("role.supervisor") }) });   // an actor, its role one level down

        Assert.Equal("the {agent} (x)", lexicon.Say(Text.Of(tricky.Key, tricky.Args), "en"));
        Assert.Equal("the builder agent (the supervisor (x))", lexicon.Say(new Text(part, null), "en"));
        Assert.Equal("构建者（担任主管的智能体（x））", lexicon.Say(new Text(part, null), "zh-Hans"));
        // A Latin value is spaced from Chinese, a Chinese one joins it, as the page draws them.
        Assert.Equal("担任 QA 的智能体（x）", lexicon.Say(Text.Of("actor.holder", new Dictionary<string, string> { ["role"] = "QA", ["agent"] = "x" }), "zh-Hans"));
    }

    [Fact]
    public void An_agents_id_in_words_is_said_by_its_display_name_as_the_page_says_it_and_an_agent_with_no_entry_stands_as_it_is()
    {
        var lexicon = new Lexicon(new() { ["lines.part.name"] = new() { ["en"] = "{agent} · start {part}" }, ["agents.provider.claude-code"] = new() { ["en"] = "Claude Code" } });
        Assert.Equal("Claude Code · start 1", lexicon.Say(Text.Of("lines.part.name", new Dictionary<string, string> { ["agent"] = "claude-code", ["part"] = "1" }), "en"));
        Assert.Equal("stub · start 2", lexicon.Say(Text.Of("lines.part.name", new Dictionary<string, string> { ["agent"] = "stub", ["part"] = "2" }), "en"));
    }
}
