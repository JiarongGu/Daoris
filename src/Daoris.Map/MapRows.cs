using System.Globalization;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Kernel.Rows;
using Button = Daoris.Kernel.Rows.RowAction;
using RowEvidence = Daoris.Kernel.Rows.Evidence;

namespace Daoris.Map;

/// <summary>The window's dependencies over the same matcher and corrections as the report. The feed publishes one reading of the map to both ends of each edge.</summary>
public sealed class MapRows : IRowSource, IDisposable
{
    readonly RepositoryMap map;
    readonly Func<RepoId, Task> refresh;
    readonly RowFeed feed;
    readonly RowEvidence asOf;
    readonly IPermits permits;
    readonly IActors actors;
    readonly Dictionary<string, EdgeKey> corrections = [];

    public MapRows(RepositoryMap map, TimeProvider clock, Func<RepoId, Task> refresh, IPermits permits, IActors actors)
    {
        (this.map, this.refresh, this.permits, this.actors) = (map, refresh, permits, actors);
        asOf = new RowEvidence("measured", clock.GetUtcNow(), null);
        feed = new RowFeed(asOf.AsOf.ToUnixTimeMilliseconds(), Build);
        map.Changed += feed.Refresh;
    }

    public string Kind => "map";
    public IAsyncEnumerable<RowChange> Watch(CancellationToken ct) => feed.Watch(ct);
    public void Dispose() => map.Changed -= feed.Refresh;

    public async Task<Answer> PressAsync(Press press, CancellationToken ct)
    {
        if (press.By is not { } by || !permits.Holds(by, Acts.Configure)) return Refuse("permission");
        ct.ThrowIfCancellationRequested();
        if (press.Verb == "refresh")
        {
            if (feed.Find(press.RowId) is not { Subject: { } name } pane || !pane.Offers("refresh")) return Refuse("act");
            var repo = new RepoId(name);
            await refresh(repo).WaitAsync(ct);
            var why = map.Coverage(repo)?.Failure;
            var updated = feed.Find(pane.Id) ?? pane;
            return new Answer(updated, null)
            {
                Notice = why is null ? new PressNotice(WordsOf("done.refresh", ("repo", name)))
                    : new PressNotice(WordsOf("done.refresh-failed", ("repo", name), ("why", why)), Failed: true),
            };
        }

        lock (feed.Gate)
        {
            if (feed.Find(press.RowId) is not { Subject: { } name } row || !row.Offers(press.Verb)) return Refuse("act");
            var reason = Field(press.Payload, "reason");
            if (reason is null) return Refuse("reason");   // the overlay's facts require a reason
            var repo = new RepoId(name);
            EdgeKey edge;
            if (press.Verb == "add")
            {
                var pickedRepo = Field(press.Payload, "repo");
                var other = map.Repositories.FirstOrDefault(r => r != repo && RepositoryChoice(r) == pickedRepo);
                if (other is null) return Refuse("repository");
                var pickedKind = Field(press.Payload, "kind");
                var kind = map.Kinds.FirstOrDefault(k => KindChoice(k) == pickedKind);
                if (kind is null) return Refuse("kind");
                if (Field(press.Payload, "key") is not { } key) return Refuse("key");
                edge = new EdgeKey(repo, other, new Surface(kind, key));
            }
            else if (!corrections.TryGetValue(row.Id, out edge!)) return Refuse("act");

            map.Correct(Enum.Parse<CorrectionAct>(press.Verb, ignoreCase: true), edge, reason, by.Id);
            var changed = feed.Find(EdgeId(repo, edge));
            return new Answer(changed ?? feed.Find(Pane(repo))!, null)
            {
                Made = press.Verb == "add" ? changed?.Id : null,
                Notice = new PressNotice(WordsOf($"done.{press.Verb}", ("kind", edge.Surface.Kind), ("key", edge.Surface.Key))),
            };
        }
    }

    static string? Field(JsonElement? payload, string field) => payload is { ValueKind: JsonValueKind.Object } obj
        && obj.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { } said
        && !string.IsNullOrWhiteSpace(said) ? said : null;

    static Answer Refuse(string why) => new(null, WordsOf($"refused.{why}"));
    static string Pane(RepoId repo) => $"map/{repo.Value}";
    static string RepositoryChoice(RepoId repo) => $"repository/{repo.Value}";
    static string KindChoice(string kind) => $"map-kind/{Uri.EscapeDataString(kind)}";
    static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    static string Direction(RepoId repo, EdgeKey edge) => edge.Consumer == repo ? "uses" : "used-by";
    static RepoId Other(RepoId repo, EdgeKey edge) => edge.Consumer == repo ? edge.Provider : edge.Consumer;
    static string EdgeId(RepoId repo, EdgeKey edge) => $"{Pane(repo)}/{Direction(repo, edge)}/{Other(repo, edge).Value}/{Uri.EscapeDataString(edge.Surface.Kind.ToUpperInvariant())}/{Uri.EscapeDataString(edge.Surface.Key.ToUpperInvariant())}";
    static Words WordsOf(string key, params (string Name, string Value)[] args) => new($"map.{key}", args.Length == 0 ? null : args.ToDictionary(a => a.Name, a => a.Value));
    static Text Say(string key, params (string Name, string Value)[] args) => new(WordsOf(key, args), null);
    static Button ActFor(string verb, bool needs = false) => new(verb, WordsOf($"act.{verb}"), false, Needs: needs);
    static Words Freshness(bool stale) => WordsOf(stale ? "freshness.stale" : "freshness.fresh");
    static Text SurfaceOf(Surface surface) => Say("surface", ("kind", surface.Kind), ("key", surface.Key));

    Row RowOf(string id, RepoId? repo, Text title, Shape shape = Shape.Item, Text? detail = null, IReadOnlyList<string>? children = null,
        IReadOnlyList<Button>? acts = null, RowState state = RowState.Idle, string? style = null, FormSpec? form = null, DateTimeOffset? read = null) =>
        new(id, Kind, 0, title, detail, state, null, null, null, acts ?? [], read is { } at ? new RowEvidence("read", at, null) : asOf, children ?? [], shape, repo?.Value, Form: form, Class: style);

    IReadOnlyList<Row> Build()
    {
        var repositories = map.Repositories;
        var registered = repositories.ToHashSet();
        var kinds = map.Kinds;
        var view = map.Viewed();
        var edges = view.Edges.Where(e => registered.Contains(e.Key.Consumer) && registered.Contains(e.Key.Provider)).ToList();
        var uses = edges.ToLookup(e => e.Key.Consumer);
        var usedBy = edges.ToLookup(e => e.Key.Provider);
        var unmatched = view.Unmatched.ToLookup(h => h.Evidence.Repo);
        var ambiguous = view.Ambiguous.ToLookup(a => a.Consume.Evidence.Repo);
        var rows = new List<Row>();
        string Hold(Row row) { rows.Add(row); return row.Id; }
        corrections.Clear();
        var kindChoices = kinds.Select(k => Hold(RowOf(KindChoice(k), null, Text.Written(k)))).ToArray();

        foreach (var repo in repositories)
        {
            var id = Pane(repo);
            var covered = map.Coverage(repo);
            var known = covered is { Commit.Length: > 0 };
            string Group(string name, IReadOnlyList<string> members) => Hold(RowOf($"{id}/{name}", repo, Say(name), Shape.Region,
                members.Count == 0 && known ? Say("empty") : null, members));
            List<string> sections = [
                Group("uses", [.. uses[repo].Select(e => Hold(EdgeRow(repo, e, view.History[e.Key], Hold)))]),
                Group("used-by", [.. usedBy[repo].Select(e => Hold(EdgeRow(repo, e, view.History[e.Key], Hold)))]),
            ];
            if (unmatched.Contains(repo))
            {
                var missing = unmatched[repo].Select((h, n) => RowOf($"{id}/unmatched/{n}", repo, SurfaceOf(h.Surface), detail: Say("where", ("path", h.Evidence.Path), ("line", Number(h.Evidence.Line)))));
                sections.Add(Group("unmatched", [.. missing.Select(Hold)]));
            }
            if (ambiguous.Contains(repo))
            {
                var candidates = ambiguous[repo].Select((a, n) => RowOf($"{id}/ambiguous/{n}", repo, SurfaceOf(a.Consume.Surface),
                    detail: Say("candidates", ("candidates", Words.List(a.Candidates.Select(c => c.Value).Order(StringComparer.Ordinal))))));
                sections.Add(Group("ambiguous", [.. candidates.Select(Hold)]));
            }
            sections.Add($"{id}/coverage");

            var otherChoices = repositories.Where(r => r != repo).Select(RepositoryChoice).ToArray();
            if (otherChoices.Length > 0)
            {
                var add = Hold(RowOf($"{id}/add", repo, Say("add.title"), Shape.Form, children: [.. otherChoices, .. kindChoices],
                    form: ReasonForm("add") with { Fields = [
                        new FormField("repo", WordsOf("field.repository"), true, otherChoices),
                        new FormField("kind", WordsOf("field.kind"), true, kindChoices),
                        new FormField("key", WordsOf("field.key"), true),
                    ] }));
                sections.Add(Hold(RowOf($"{id}/addition", repo, Say("add.title"), Shape.Entry, children: [add], style: "stated")));
            }
            Hold(Coverage(repo, covered, Hold));
            Hold(RowOf(id, repo, Say("title"), Shape.Region, children: sections, acts: [ActFor("refresh")], state: covered?.Failure is null ? RowState.Idle : RowState.Failed));
        }
        return rows;
    }

    static FormSpec ReasonForm(string verb) => new(ActFor(verb, needs: true), "reason", WordsOf("field.reason"), Required: true);

    Row EdgeRow(RepoId repo, Edge edge, IEnumerable<Correction> history, Func<Row, string> hold)
    {
        var (id, surface) = (EdgeId(repo, edge.Key), edge.Key.Surface);
        string Group(string name, IReadOnlyList<string> members) => hold(RowOf($"{id}/{name}", repo, Say(name), Shape.Region,
            members.Count == 0 ? Say("empty") : null, members));
        string EvidenceGroup(string side, IReadOnlyList<Evidence> evidence) => Group(side, [.. evidence.Select((e, n) => hold(EvidenceRow($"{id}/{side}/{n}", repo, e)))]);
        List<string> children = [EvidenceGroup("consumes", edge.Consumed), EvidenceGroup("provides", edge.Provided)];
        var historyRows = history.Select((c, n) =>
        {
            var title = new Words($"map.history.{c.Act.ToString().ToLowerInvariant()}", Parts: new Dictionary<string, Words> { ["by"] = actors.Describe(c.By) });
            return hold(RowOf($"{id}/history/{n}", repo, new Text(title, null), detail: Text.Written(c.Reason)));
        });
        children.Add(Group("history", [.. historyRows]));

        string[] verbs = edge.Status switch
        {
            EdgeStatus.Suppressed or EdgeStatus.Added => ["pin", "restore"],
            EdgeStatus.Pinned => ["suppress", "restore"],
            EdgeStatus.PinnedNoEvidence => ["restore"],
            _ => ["pin", "suppress"],
        };
        var correct = $"{id}/correct";
        corrections[correct] = edge.Key;
        children.Add(hold(RowOf(correct, repo, Say("correction.title"), Shape.Form, acts: [.. verbs.Skip(1).Select(v => ActFor(v, needs: true))], form: ReasonForm(verbs[0]))));

        var words = new Dictionary<string, Words>
        {
            ["rung"] = WordsOf($"rung.{edge.Rung.ToString().ToLowerInvariant()}"),
            ["freshness"] = edge.Evidenced ? Freshness(edge.Consumed.Concat(edge.Provided).Any(e => e.Stale)) : WordsOf("freshness.no-evidence"),
        };
        var by = edge.Status is EdgeStatus.Added or EdgeStatus.Pinned;
        if (by) words["by"] = actors.Describe(history.Last().By);
        else if (edge.Status != EdgeStatus.Found) words["status"] = WordsOf($"status.{(edge.Status == EdgeStatus.PinnedNoEvidence ? "pinned-no-evidence" : "suppressed")}");
        var args = new Dictionary<string, string> { ["kind"] = surface.Kind, ["key"] = surface.Key };
        var key = by ? $"map.edge.{edge.Status.ToString().ToLowerInvariant()}" : words.ContainsKey("status") ? "map.edge.corrected" : "map.edge.detail";
        return RowOf(id, repo, Text.Written(Other(repo, edge.Key).Value), Shape.Entry, new Text(new Words(key, args, words), null),
            children, style: "stated");
    }

    Row EvidenceRow(string id, RepoId repo, Evidence evidence)
    {
        var source = evidence.Source == "declared" ? WordsOf("source.declared") : WordsOf("source.reader", ("reader", evidence.Source));
        var detail = new Words("map.evidence.detail", new Dictionary<string, string> { ["commit"] = evidence.Commit },
            new Dictionary<string, Words> { ["source"] = source, ["freshness"] = Freshness(evidence.Stale) });
        return RowOf(id, repo, Say("evidence.location", ("repo", evidence.Repo.Value), ("path", evidence.Path), ("line", Number(evidence.Line))), detail: new Text(detail, null));
    }

    Row Coverage(RepoId repo, Covered? covered, Func<Row, string> hold)
    {
        var id = $"{Pane(repo)}/coverage";
        Text Title(string key, params (string Name, string Value)[] args) => Say($"coverage.{key}", args);
        if (covered is null) return RowOf(id, repo, Title("title"), detail: Title("pending"));
        if (covered.Commit.Length == 0) return RowOf(id, repo, Title("title"), detail: Title("failed", ("why", covered.Failure!)), state: RowState.Failed);

        var facts = new List<Text>();
        if (covered.Readers.Count == 0) facts.Add(Title("no-readers"));
        facts.AddRange(covered.Readers.OrderBy(r => r.Key, StringComparer.Ordinal).Select(r => Title("reader", ("reader", r.Key), ("count", Number(r.Value)))));
        facts.Add(Title("skipped", ("count", Number(covered.Excluded))));
        facts.AddRange(covered.Unread.OrderBy(u => u.Key, StringComparer.Ordinal).Select(u => Title("unread", ("type", u.Key), ("count", Number(u.Value)))));
        facts.AddRange(covered.Unreadable.Select(u => Title("unreadable", ("path", u.Path), ("why", u.Why))));
        facts.AddRange(covered.Notes.Select(n => Title("note", ("path", n.Path), ("why", n.Why))));
        var words = covered.Failure is { } why
            ? WordsOf("coverage.failed-after", ("commit", covered.Commit), ("why", why))
            : WordsOf(covered.Moved ? "coverage.moved" : "coverage.read", ("commit", covered.Commit));
        words = words with { Times = new Dictionary<string, DateTimeOffset> { ["at"] = covered.At } };
        return RowOf(id, repo, Title("title"), Shape.Entry, new Text(words, null), [.. facts.Select((f, n) => hold(RowOf($"{id}/{n}", repo, f)))],
            state: covered.Failure is null ? RowState.Idle : RowState.Failed, style: "stated", read: covered.At);
    }
}
