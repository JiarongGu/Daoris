using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Xunit;

namespace Daoris.Views.Tests;

/// <summary>The palette: what it lists for a query, in the reader's language, ranked by Views (the page ranks and matches nothing), and how a press on one of its rows is routed.</summary>
public class PaletteTests
{
    static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    static Row Line(string key, string title, RowState state, int minutes) =>
        new($"line/{key}", "line", 1, Text.Written(title), null, state, null, Noon.AddMinutes(minutes), null, [], new Evidence("read", Noon, null), [], Shape.Line, key);

    static Row Question(string id, string subject, params Act[] acts) =>
        new(id, "question", 1, Text.Written("Merge the orchard change?"), null, RowState.NeedsYou, null, Noon, null, acts, new Evidence("read", Noon, null), [], Shape.Card, subject);

    static readonly Act Yes = new("yes", new Words("work.act.yes"), false), No = new("no", new Words("work.act.no"), false), Erase = new("erase", new Words("work.act.erase"), true);

    static IEnumerable<string> Ids(Palette.Found found) => found.Rows.Select(r => r.Id);

    [Fact]
    public void An_empty_query_lists_the_places_the_conversations_and_the_acts_a_row_offers_but_never_an_irreversible_one()
    {
        var rows = new[] { Line("a", "Orchard build", RowState.NeedsYou, 1), Line("b", "Weather outage", RowState.Working, 2), Question("question/1", "a", Yes, No, Erase) };

        var found = Palette.Find(rows, DateTimeOffset.MinValue, "", "en", false, Noon);

        Assert.Equal(["command/place/home", "command/place/asks", "command/place/studio", "command/entry/question/1", "command/entry/line/b", "command/act/question/1/yes", "command/act/question/1/no"], Ids(found));
        Assert.All(found.Rows, r => Assert.Equal((Shape.Command, "command"), (r.Shape, r.Kind)));
        Assert.Equal("session/a", found.Rows.Single(r => r.Id == "command/entry/question/1").Opens);
        Assert.Equal(new Press("question/1", "yes", null), found.Routes["command/act/question/1/yes"]);
        Assert.Equal("yes", found.Rows.Single(r => r.Id == "command/act/question/1/yes").Acts.Single().Verb);
    }

    [Fact]
    public void A_query_keeps_what_matches_best_first_and_the_last_row_asks_the_front_desk_with_the_words()
    {
        var rows = new[] { Line("z", "zoo requests", RowState.Working, 1), Line("o", "open quest", RowState.Working, 2), Line("w", "weather", RowState.Working, 3) };

        var found = Palette.Find(rows, DateTimeOffset.MinValue, "oq", "en", false, Noon);

        Assert.Equal(["command/entry/line/o", "command/entry/line/z", "command/ask"], Ids(found));   // initials beat a scatter; the weather has no q
        var ask = found.Rows[^1];
        Assert.Equal(("views.palette.ask", "oq"), (ask.Title.Words!.Key, ask.Title.Words.Args!["query"]));
        Assert.DoesNotContain("command/ask", Ids(Palette.Find(rows, DateTimeOffset.MinValue, "", "en", false, Noon)));   // nothing typed, nothing to ask
    }

    [Fact]
    public void Settings_are_found_by_name_in_the_readers_language_once_the_place_that_shows_them_exists()
    {
        var rows = Array.Empty<Row>();
        static bool Anywhere(string place) => true;

        Assert.Contains("command/setting/theme", Ids(Palette.Find(rows, DateTimeOffset.MinValue, "主题", "zh-Hans", false, Noon, Anywhere)));
        Assert.Contains("command/setting/theme", Ids(Palette.Find(rows, DateTimeOffset.MinValue, "theme", "en", false, Noon, Anywhere)));
        Assert.DoesNotContain("command/setting/theme", Ids(Palette.Find(rows, DateTimeOffset.MinValue, "主题", "en", false, Noon, Anywhere)));   // the other language's name is not the reader's
        Assert.DoesNotContain("command/setting/theme", Ids(Palette.Find(rows, DateTimeOffset.MinValue, "theme", "en", false, Noon)));   // no place shows settings yet, so none is offered
    }

    [Fact]
    public void The_sides_search_is_the_palette_filtered_to_the_sides_own_conversations()
    {
        var rows = new[] { Line("a", "Orchard build", RowState.Working, 1), Line("b", "Weather outage", RowState.Working, 2) };

        Assert.Equal(["command/entry/line/a", "command/entry/line/b"], Ids(Palette.Find(rows, DateTimeOffset.MinValue, "", "en", true, Noon)));
        Assert.Equal(["command/entry/line/b"], Ids(Palette.Find(rows, DateTimeOffset.MinValue, "wea", "en", true, Noon)));   // no places, no settings, no ask row
    }

    sealed class Clock(DateTimeOffset now) : IClock { public DateTimeOffset Now { get; set; } = now; }

    sealed class Questions(Row question) : IRowSource
    {
        public List<Press> Pressed { get; } = [];
        public string Kind => "question";
        public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            yield return new Upserted(question);
            await Task.Delay(Timeout.Infinite, ct);
        }
        public Task<Answer> PressAsync(Press press, CancellationToken ct) { Pressed.Add(press); return Task.FromResult(new Answer(question, null)); }
    }

    [Fact]
    public async Task A_press_on_an_act_row_of_the_palette_goes_to_the_row_it_is_about_as_the_owner_and_one_the_palette_never_listed_is_refused()
    {
        var question = Question("question/1", "a", Yes, No);
        var unit = new Questions(question);
        var clock = new Clock(Noon);
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "daoris.json"))) root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("no repository root above the tests");
        using var service = new ViewService([unit], Path.Combine(root, "_fixtures", "views-palette", Guid.NewGuid().ToString("N")[..8]), clock, () => { }, _ => { });
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (true)
        {
            var next = service.Changed();
            if (service.Compose("palette", DateTimeOffset.MinValue, 50, "", "en").ContainsKey("command/act/question/1/no")) break;
            await next.WaitAsync(deadline.Token);
        }
        var owner = new Actors(Path.Combine(root, "_fixtures", "views-palette", Guid.NewGuid().ToString("N")[..8]), clock).Owner;

        var answer = await service.PressAsync(owner, new Press("command/act/question/1/no", "no", null), CancellationToken.None);
        var unlisted = await service.PressAsync(owner, new Press("command/act/question/1/erase", "erase", null), CancellationToken.None);

        Assert.Equal("question/1", answer.Row!.Id);
        Assert.Equal([new Press("question/1", "no", null)], unit.Pressed);
        Assert.Equal("views.refused.row", unlisted.Refusal!.Key);
    }
}
