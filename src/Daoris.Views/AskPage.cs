using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>The asks as places: the list (the asks newest first, each opening its page) and one ask's page, from the rows the units published. An ask names its quests;
/// a quest names its repository (`Class`); a line, its run, its changes and a wait name the quest by `Subject`. Views chooses, groups by repository and words; the states
/// and waits are the units'. A lane takes the line's state and wait where the line exists (else the quest's), and a wait between two lanes of the ask is a row Delivery
/// publishes about a run queued for the landing another quest holds.</summary>
static class AskPage
{
    public const string Prefix = "ask/";

    public sealed record Page(IReadOnlyList<Section> Main, Region Rail, IReadOnlyList<Row> Extra);

    /// <summary>The side of the list and of a page: the asks, newest first, each opening its page (an ask's row id is its place's name).</summary>
    public static (Region Side, IReadOnlyDictionary<string, string> Opens) Side(IReadOnlyCollection<Row> rows)
    {
        var asks = rows.Where(r => r.Kind == "ask").OrderByDescending(HomePlace.At).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
        return (new Region(Places.Side, [new Section("side/asks", "views.asks.list", [.. asks.Select(a => a.Id)])], []), asks.ToDictionary(a => a.Id, a => a.Id));
    }

    static string Key(Row quest) => quest.Id["quest/".Length..];

    static Row Made(string id, string kind, Shape shape, Text title, Text? detail, RowState state, Text? waits, DateTimeOffset? since, DateTimeOffset? deadline, Evidence evidence, IReadOnlyList<string> children, string? subject, string? opens = null) =>
        new(id, kind, 1, title, detail, state, waits, since, deadline, [], evidence, children, shape, subject, opens);

    public static Page Of(string place, IReadOnlyCollection<Row> rows)
    {
        var ask = rows.FirstOrDefault(r => r.Id == place && r.Kind == "ask");
        var quests = (ask?.Children ?? []).Select(c => rows.FirstOrDefault(r => r.Id == c && r.Kind == "quest")).OfType<Row>().OrderBy(HomePlace.At).ThenBy(r => r.Id, StringComparer.Ordinal).ToList();
        var keys = quests.Select(Key).ToHashSet();
        var extra = new List<Row>();
        IReadOnlyList<string> Put(IEnumerable<Row> made) { var list = made.ToList(); extra.AddRange(list); return [.. list.Select(r => r.Id)]; }
        var asked = ask?.Id["ask/".Length..] ?? "";

        // The owner's words, as they spoke them, and what the ask stands at.
        var head = ask is null ? [] : Put([Made($"head/{asked}", "head", Shape.Line, Text.Of("views.ask.title"), ask.Detail, ask.State, null, ask.Since, null, ask.Evidence, [], asked)]);
        var words = ask is null ? [] : Put([Made($"words/{asked}", "words", Shape.SaidOwner, ask.Title, null, RowState.Idle, null, ask.Since, null, ask.Evidence, [], asked)]);

        // A requirement and its proofs; a proof opens the line that gave it where that line exists.
        var needs = rows.Where(r => r.Kind == "need" && r.Subject == asked).OrderBy(r => r.Id, StringComparer.Ordinal).ToList();
        foreach (var proof in needs.SelectMany(n => n.Children).Select(c => rows.FirstOrDefault(r => r.Id == c && r.Kind == "proof")).OfType<Row>())
            extra.Add(rows.Any(r => r.Kind == "line" && r.Subject == proof.Subject) ? proof with { Opens = $"session/{proof.Subject}" } : proof);

        // A lane for each quest, under its repository: the line's state and wait, and the delivery run under it.
        var groups = new List<string>();
        var titles = quests.ToDictionary(Key, q => q.Title);
        foreach (var repo in quests.GroupBy(q => q.Class ?? "").OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var lanes = new List<string>();
            foreach (var quest in repo)
            {
                var key = Key(quest);
                var line = rows.FirstOrDefault(r => r.Kind == "line" && r.Subject == key);
                var run = rows.Where(r => r.Kind == "run" && r.Subject == key).OrderByDescending(HomePlace.At).FirstOrDefault();
                var over = quest.State is RowState.Done or RowState.Off;
                var children = run is null ? [] : Put([Made($"lane/{key}/run", "lane-run", Shape.Item, run.Title, run.Detail, run.State, run.WaitsOn, run.Since, run.Deadline, run.Evidence, [], key)]);
                lanes.AddRange(Put([Made($"lane/{key}", "lane", Shape.Lane, quest.Title, line?.Detail, over || line is null ? quest.State : line.State, over ? null : line?.WaitsOn ?? quest.WaitsOn, quest.Since, over ? null : line?.Deadline, line?.Evidence ?? quest.Evidence, children, key, line is null ? null : $"session/{key}")]));
            }
            groups.AddRange(Put([Made($"lane-group/{asked}/{repo.Key}", "lane-group", Shape.Region, Text.Written(repo.Key), null, RowState.Idle, null, null, null, ask!.Evidence, lanes, asked)]));
        }

        // What waits on what: a run queued for another quest's landing, where both quests are lanes of this ask.
        var edges = Put(rows.Where(r => r.Kind == "wait" && r.Subject is { } s && keys.Contains(s) && r.Class is { } on && keys.Contains(on) && s != on).OrderBy(r => r.Subject, StringComparer.Ordinal).ThenBy(r => r.Id, StringComparer.Ordinal)
            .Select(w => Made($"edge/{w.Subject}", "edge", Shape.Item, Text.Of("views.ask.waits-on", new Dictionary<string, string> { ["lane"] = titles[w.Subject!].Authored ?? "", ["on"] = titles[w.Class!].Authored ?? "" }),
                Text.Of("views.ask.waits-landing"), RowState.Waiting, null, w.Since, null, w.Evidence, [], w.Subject, rows.Any(r => r.Kind == "line" && r.Subject == w.Subject) ? $"session/{w.Subject}" : null)));

        var lines = quests.GroupBy(q => q.Class ?? "", q => Key(q));
        var rail = SessionRail.OfAsk(lines, rows);
        extra.AddRange(rail.Extra);
        IReadOnlyList<Section> main =
        [
            new("section/ask", "views.ask.header", head),
            new("section/words", "views.ask.words", words),
            new("section/needs", "views.ask.needs", Places.Ids(needs), Detail: needs.Count == 0 ? Text.Of("views.ask.needs.none") : null),
            new("section/lanes", "views.ask.lanes", groups, Detail: quests.Count == 0 ? Text.Of("views.ask.lanes.none") : null),
            new("section/waits", "views.ask.waits", edges, Detail: edges.Count == 0 ? Text.Of("views.ask.waits.none") : null),
        ];
        return new(main, rail.Region, extra);
    }
}
