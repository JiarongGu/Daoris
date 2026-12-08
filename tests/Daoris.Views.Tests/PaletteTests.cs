using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

/// <summary>The palette: what it lists for a query, in the reader's language, ranked by Views (the page ranks and matches nothing), and how a press on one of its rows is routed.</summary>
public class PaletteTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    static Row SessionRow(string key, string title, RowState state, int minutes) =>
        new($"line/{key}", "line", 1, Text.Written(title), null, state, null, Noon.AddMinutes(minutes), null, [], new Evidence("read", Noon, null), [], Shape.Inline, key);

    static Row Question(string id, string subject, params RowAction[] acts) =>
        new(id, "question", 1, Text.Written("Merge the orchard change?"), null, RowState.NeedsYou, null, Noon, null, acts, new Evidence("read", Noon, null), [], Shape.Card, subject);

    static readonly RowAction Yes = new("yes", new Words("work.act.yes"), false), No = new("no", new Words("work.act.no"), false), Erase = new("erase", new Words("work.act.erase"), true), Name = new("name", new Words("work.act.name"), false, true);

    static readonly Lexicon Words = Lexicon.Of([typeof(ViewService).Assembly]);


    static IEnumerable<string> Ids(Palette.Found found) => found.Rows.Select(r => r.Id);

    [Fact]
    public void The_same_act_on_two_rows_is_listed_with_the_row_each_belongs_to_so_two_lines_are_never_alike()
    {
        Row Fact(string id) => new(id + "/folder", "fact", 0, Text.Of("copies.fact.folder"), null, RowState.Idle, null, null, null, [new RowAction("open-folder", new Words("copies.act.open-folder"), false)], new Evidence("read", Noon, null), [], Shape.Inline, id);
        Row Copy(string id, string repo) => new(id, "copy", 0, Text.Written(repo), null, RowState.Idle, null, null, null, [], new Evidence("read", Noon, null), [id + "/folder"], Shape.Inline, id);
        var found = Palette.Find([Copy("copy/1", "atlas"), Fact("copy/1"), Copy("copy/2", "lantern"), Fact("copy/2")], Noon, "", "en-US", false, Noon, Words);
        var opens = found.Rows.Where(r => r.Id.StartsWith("command/act/", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, opens.Count);
        Assert.Equal(["atlas", "lantern"], opens.Select(r => r.Detail!.Words!.Args!["on"]));
    }

    [Fact]
    public void A_session_that_waits_lists_its_one_press_acts_once_on_its_line_and_an_act_that_is_a_link_is_never_one()
    {
        var finish = new RowAction("finish", new Words("work.act.finish"), false);
        var role = new RowAction("to-role", new Words("work.act.to-role"), false, Opens: "settings/risk");
        var rows = new[] { SessionRow("a", "Orchard build", RowState.Working, 1), SessionRow("c", "Quiet wait", RowState.NeedsYou, 2) with { Acts = [finish] }, Question("question/1", "a", Yes, role) };

        var ids = Ids(Palette.Find(rows, DateTimeOffset.MinValue, "", "en", false, Noon, Words)).ToList();

        Assert.Equal(["command/act/line/c/finish"], ids.Where(id => id.EndsWith("/finish", StringComparison.Ordinal)));
        Assert.DoesNotContain(ids, id => id.EndsWith("/to-role", StringComparison.Ordinal));
    }

    [Fact]
    public void A_time_in_words_is_said_in_local_time_as_the_readers_language_writes_the_day_and_the_clock_so_a_search_matches_what_the_page_shows()
    {
        var at = new DateTimeOffset(2026, 12, 2, 3, 40, 37, TimeSpan.Zero);
        var exit = new Text(new Words("views.strip.count", null, null, new Dictionary<string, DateTimeOffset> { ["count"] = at }), null);
        Assert.Contains(at.LocalDateTime.ToString("yyyy年M月d日 HH:mm", System.Globalization.CultureInfo.InvariantCulture), Words.Say(exit, "zh-Hans"));
        Assert.Contains(at.LocalDateTime.ToString("MMM d, yyyy, h:mm tt", System.Globalization.CultureInfo.InvariantCulture), Words.Say(exit, "en"));
    }

    [Fact]
    public void An_empty_query_lists_the_places_the_conversations_and_the_acts_a_row_offers_but_never_an_irreversible_one_or_one_that_needs_roots_words()
    {
        var rows = new[] { SessionRow("a", "Orchard build", RowState.NeedsYou, 1), SessionRow("b", "Weather outage", RowState.Working, 2), Question("question/1", "a", Yes, No, Erase, Name),
            SessionRow("x", "Stub status", RowState.Idle, 0) with { Id = "plugin-row/stub/status/ready", Kind = "plugin-row", Acts = [Yes] } };   // a plugin's row keeps to where it came from

        var found = Palette.Find(rows, DateTimeOffset.MinValue, "", "en", false, Noon, Words);

        Assert.Equal(["command/place/home", "command/place/settings", "command/entry/need/question/1", "command/entry/line/b", "command/setting/theme", "command/setting/language", "command/setting/risk", "command/setting/times", "command/setting/accounts", "command/setting/roles", "command/setting/repositories", "command/setting/plugins", "command/setting/history", "command/act/question/1/yes", "command/act/question/1/no"], Ids(found));   // the places first, the acts last
        Assert.All(found.Rows, r => Assert.Equal((Shape.Command, "command"), (r.Shape, r.Kind)));
        Assert.Equal(["settings", "settings", "settings/risk", "settings", "settings/accounts", "settings/roles", "settings/repositories", "settings/plugins", "settings/risk"],
            found.Rows.Where(r => r.Id.StartsWith("command/setting/", StringComparison.Ordinal)).Select(r => r.Opens));   // every section of Settings is found by its name, History in Permissions
        Assert.Equal("session/a", found.Rows.Single(r => r.Id == "command/entry/need/question/1").Opens);
        Assert.Equal("yes", found.Rows.Single(r => r.Id == "command/act/question/1/yes").Acts.Single().Verb);
    }

    [Fact]
    public void A_query_keeps_what_matches_best_first_and_the_last_row_asks_the_assistant_with_the_words()
    {
        var rows = new[] { SessionRow("z", "zoo requests", RowState.Working, 1), SessionRow("o", "open query", RowState.Working, 2), SessionRow("w", "weather", RowState.Working, 3), SessionRow("m", "", RowState.Idle, 0) with { Id = "line/m", Class = "main", Subject = "m" } };   // her session takes the words

        var found = Palette.Find(rows, DateTimeOffset.MinValue, "oq", "en", false, Noon, Words);

        Assert.Equal(["command/entry/line/o", "command/entry/line/z", "command/ask"], Ids(found));   // initials beat a scatter; the weather has no q
        var ask = found.Rows[^1];
        Assert.Equal(("views.palette.ask", "oq"), (ask.Title.Words!.Key, ask.Title.Words.Args!["query"]));
        Assert.DoesNotContain("command/ask", Ids(Palette.Find(rows, DateTimeOffset.MinValue, "", "en", false, Noon, Words)));   // nothing typed, nothing to ask
        var route = found.Routes["command/ask"];   // its press puts the words typed to the assistant
        Assert.Equal(("line/m", "say", "oq"), (route.RowId, route.Verb, route.Payload?.GetProperty("words").GetString()));
        Assert.Equal("session/m", ask.Opens);   // the window opens her session, where the words stand
    }

    [Fact]
    public void Settings_are_found_by_name_in_the_readers_language_once_the_place_that_shows_them_exists()
    {
        var rows = Array.Empty<Row>();
        static bool Anywhere(string place) => true;

        Assert.Contains("command/setting/theme", Ids(Palette.Find(rows, DateTimeOffset.MinValue, "主题", "zh-Hans", false, Noon, Words, Anywhere)));
        Assert.Contains("command/setting/theme", Ids(Palette.Find(rows, DateTimeOffset.MinValue, "theme", "en", false, Noon, Words, Anywhere)));
        Assert.DoesNotContain("command/setting/theme", Ids(Palette.Find(rows, DateTimeOffset.MinValue, "主题", "en", false, Noon, Words, Anywhere)));   // the other language's name is not the reader's
        Assert.DoesNotContain("command/setting/theme", Ids(Palette.Find(rows, DateTimeOffset.MinValue, "theme", "en", false, Noon, Words, _ => false)));   // where no place shows settings, none is offered
    }

    [Fact]
    public void An_account_is_found_by_its_label_its_provider_or_its_plan_and_opens_the_accounts_page_at_it()
    {
        Row Part(string id, string kind, Text title, Text? detail) => SessionRow("x", "", RowState.Idle, 0) with { Id = id, Kind = kind, Title = title, Detail = detail, Shape = Shape.Fact, Subject = null };
        Row Account(string id, string provider, params Row[] parts) => SessionRow("x", provider, RowState.Idle, 0) with { Id = id, Kind = "account", Shape = Shape.Account, Subject = null, Children = [.. parts.Select(p => p.Id)] };
        var workName = Part("claude-code-1/name", "name", Text.Written("Name"), Text.Written("Work max"));
        var workPlan = Part("claude-code-1/plan", "plan", Text.Written("Plan: max"), null);
        var teamPlan = Part("codex-acp-1/plan", "plan", Text.Written("Plan: team"), null);
        var rows = new[] { Account("claude-code-1", "claude-code account", workName, workPlan), Account("codex-acp-1", "codex-acp account", teamPlan), workName, workPlan, teamPlan };

        string[] Found(string query) => [.. Palette.Find(rows, DateTimeOffset.MinValue, query, "en", false, Noon, Words).Rows.Where(r => r.Id.StartsWith("command/account/", StringComparison.Ordinal)).Select(r => r.Id)];

        Assert.Equal(["command/account/claude-code-1"], Found("work"));   // by its label
        Assert.Equal(["command/account/codex-acp-1"], Found("codex-acp"));   // by its provider
        Assert.Equal(["command/account/codex-acp-1"], Found("plan: team"));   // by its plan
        var hit = Palette.Find(rows, DateTimeOffset.MinValue, "work", "en", false, Noon, Words).Rows.Single(r => r.Id == "command/account/claude-code-1");
        Assert.Equal(("settings/accounts", "claude-code-1", "Work max"), (hit.Opens, hit.Subject, hit.Title.Authored));   // the page opens at the account the row names
        Assert.Empty(Palette.Find(rows, DateTimeOffset.MinValue, "work", "en", true, Noon, Words).Rows);   // the side's search is the conversations'
    }

    [Fact]
    public void A_loose_query_never_puts_an_act_first_while_a_place_matches_and_an_act_that_installs_or_removes_is_never_a_row()
    {
        Row Part(string id, string kind, Text title, Text? detail) => SessionRow("x", "", RowState.Idle, 0) with { Id = id, Kind = kind, Title = title, Detail = detail, Shape = Shape.Fact, Subject = null };
        var name = Part("claude-code-1/name", "name", Text.Written("Name"), Text.Written("Work max"));
        var account = SessionRow("x", "claude-code account", RowState.Idle, 0) with { Id = "claude-code-1", Kind = "account", Shape = Shape.Account, Subject = null, Children = [name.Id] };
        var adapter = SessionRow("x", "Codex account", RowState.Idle, 0) with { Id = "host/codex", Kind = "adapter", Subject = null, Acts = [new RowAction("install", new Words("host.act.install"), false), new RowAction("remove", new Words("host.act.remove"), false), new RowAction("stop", new Words("host.act.stop"), false)] };

        var ids = Ids(Palette.Find([adapter, account, name], DateTimeOffset.MinValue, "account", "en", false, Noon, Words)).ToList();

        Assert.DoesNotContain("/act/", ids[0]);   // a place or an opening is first
        Assert.DoesNotContain(ids, id => id.EndsWith("/install", StringComparison.Ordinal) || id.EndsWith("/remove", StringComparison.Ordinal));
        Assert.Contains("command/act/host/codex/stop", ids);   // an act that stops is offered, after the places
    }

    [Fact]
    public void The_sides_search_is_the_palette_filtered_to_the_sides_own_conversations()
    {
        var rows = new[] { SessionRow("a", "Orchard build", RowState.Working, 1), SessionRow("b", "Weather outage", RowState.Working, 2) };

        Assert.Equal(["command/entry/line/a", "command/entry/line/b"], Ids(Palette.Find(rows, DateTimeOffset.MinValue, "", "en", true, Noon, Words)));
        Assert.Equal(["command/entry/line/b"], Ids(Palette.Find(rows, DateTimeOffset.MinValue, "wea", "en", true, Noon, Words)));   // no places, no settings, no ask row
    }


    /// <summary>A unit that holds one question and, once the test lets it, the same question as it later stands.</summary>
    sealed class Questions(Row question, Row? later = null) : IRowSource
    {
        public List<Press> Pressed { get; } = [];
        public TaskCompletionSource Change { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string Kind => "question";
        public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            yield return new Upserted(question);
            await Change.Task.WaitAsync(ct);
            if (later is not null) yield return new Upserted(later);
            await Task.Delay(Timeout.Infinite, ct);
        }
        public Task<Answer> PressAsync(Press press, CancellationToken ct) { Pressed.Add(press); return Task.FromResult(new Answer(question, null)); }
    }

    static string Root()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "daoris.json"))) root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("no repository root above the tests");
        return root;
    }

    /// <summary>A service over the unit whose palette has been asked until it lists `offered`.</summary>
    static async Task<ViewService> Serving(Questions unit, FakeClock clock, string offered, CancellationToken ct)
    {
        var service = new ViewService(new FakePermits(), [unit], Path.Combine(Root(), "_fixtures", "views-palette", Guid.NewGuid().ToString("N")[..8]), clock, _ => { }, Words);
        while (true)
        {
            var next = service.Changed();
            if (service.Compose("palette", DateTimeOffset.MinValue, 50, "", "en").ContainsKey(offered)) return service;
            await next.WaitAsync(ct);
        }
    }

    static Actor Root(FakeClock clock) => new Actors(Path.Combine(Root(), "_fixtures", "views-palette", Guid.NewGuid().ToString("N")[..8]), clock).Root;

    [Fact]
    public async Task A_press_on_an_act_row_of_the_palette_goes_to_the_row_it_is_about_as_root_with_the_version_listed_and_a_verb_the_row_does_not_offer_is_refused()
    {
        var unit = new Questions(Question("question/1", "a", Yes, No));
        var clock = new FakeClock { Now = Noon };
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var service = await Serving(unit, clock, "command/act/question/1/no", deadline.Token);

        var root = Root(clock);
        var answer = await service.PressAsync(root, new Press("command/act/question/1/no", "no", null), CancellationToken.None);
        var other = await service.PressAsync(root, new Press("command/act/question/1/no", "erase", null), CancellationToken.None);

        Assert.Equal("question/1", answer.Row!.Id);
        Assert.Equal([new Press("question/1", "no", null, 1, root)], unit.Pressed);   // the unit hears who pressed from the seat
        Assert.Equal("views.refused.act", other.Refusal!.Key);
    }

    [Fact]
    public async Task A_listed_act_the_row_has_since_stopped_offering_is_refused_and_a_closed_palette_routes_nothing()
    {
        var question = Question("question/1", "a", Yes, No);
        var unit = new Questions(question, question with { Version = 2, Acts = [Yes] });
        var clock = new FakeClock { Now = Noon };
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var service = await Serving(unit, clock, "command/act/question/1/no", deadline.Token);
        var root = Root(clock);
        var changed = service.Changed();
        unit.Change.SetResult();
        await changed.WaitAsync(deadline.Token);   // the row now stands without the act the palette last listed

        var gone = await service.PressAsync(root, new Press("command/act/question/1/no", "no", null), CancellationToken.None);
        var still = await service.PressAsync(root, new Press("command/act/question/1/yes", "yes", null), CancellationToken.None);
        service.Shut("palette");
        var closed = await service.PressAsync(root, new Press("command/act/question/1/yes", "yes", null), CancellationToken.None);

        Assert.Equal("views.refused.act", gone.Refusal!.Key);
        Assert.Equal("question/1", still.Row!.Id);
        Assert.Equal([new Press("question/1", "yes", null, 1, root)], unit.Pressed);
        Assert.Equal("views.refused.row", closed.Refusal!.Key);
        Assert.False(service.Routed("command/act/question/1/yes"));
    }

    [Fact]
    public async Task A_query_that_finds_nothing_is_said_by_the_core_in_the_palettes_root_and_a_found_one_is_not()
    {
        var unit = new Questions(Question("question/1", "a", Yes, No));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var service = await Serving(unit, new FakeClock { Now = Noon }, "command/act/question/1/no", deadline.Token);

        var none = service.Compose("palette", DateTimeOffset.MinValue, 50, "zzzz", "en")["palette"];
        var some = service.Compose("palette", DateTimeOffset.MinValue, 50, "merge", "en")["palette"];

        Assert.Equal(("views.palette.nothing", "zzzz"), (none.Detail!.Words!.Key, none.Detail.Words.Args!["query"]));
        Assert.Null(some.Detail);
        Assert.Equal("Nothing matches “zzzz”", Words.Say(none.Detail, "en"));
    }

    [Fact]
    public void What_a_row_is_matched_on_is_said_once_for_its_version_and_again_when_the_row_changes()
    {
        var row = SessionRow("a", "Orchard build", RowState.Working, 1);

        var first = Words.Search(row, "en");

        Assert.Same(first, Words.Search(row, "en"));
        Assert.Equal("Orchard build ", first);
        Assert.Equal("Orchard build done", Words.Search(row with { Version = 2, Detail = Text.Written("done") }, "en"));
        Assert.Equal("Home ", Words.Search(row with { Version = 3, Title = Text.Of("views.place.home") }, "en"));
        Assert.Equal("首页 ", Words.Search(row with { Version = 3, Title = Text.Of("views.place.home") }, "zh"));   // each language is its own entry
    }
}
