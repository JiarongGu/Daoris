using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Agents;
using Daoris.Kernel.Rows;

namespace Daoris.Host;

/// <summary>Root's three composers and what they pick from, as rows: `composer/ask` (children: the registered repositories, kind `repository`, which this
/// source also publishes from `repositories.json`), `composer/repository` and `composer/account` (children: the agents the window can sign in (not a kind signed in by a key),
/// kind `choice`). A press with its words as payload (a pick as the id of the choice row) runs the very verb of the command line (`open`, `repo add`, `account add --machine`) through
/// <see cref="Verbs"/> as root, so the host stays the one place each is judged; a refusal comes back as its words. Views has already refused any press that
/// is not root's.</summary>
sealed class RootRows : IRowSource
{
    public const string ComposerKind = "composer", OpenFolder = "open-folder";

    readonly Home home;
    readonly Units units;
    readonly Verbs verbs;
    readonly Action<string>? openFolder;
    readonly DateTimeOffset start;
    readonly RowFeed feed;

    public RootRows(Home home, Units units, Verbs verbs, Daoris.Kernel.IClock clock, Action<string>? openFolder = null)
    {
        (this.home, this.units, this.verbs, this.openFolder, start) = (home, units, verbs, openFolder, clock.Now);
        feed = new(start.ToUnixTimeMilliseconds(), Build);
    }

    public string Kind => ComposerKind;

    public IAsyncEnumerable<RowChange> Watch(CancellationToken ct) => feed.Watch(ct);

    public async Task<Answer> PressAsync(Daoris.Kernel.Rows.Press press, CancellationToken ct)
    {
        if (feed.Find(press.RowId) is not { } row) return Refuse("host.refused.row");
        if (!row.Offers(press.Verb)) return Refuse("host.refused.verb");
        if (press.Verb == OpenFolder)
        {
            // The folder is the desktop's to open: the path is read here, from the home, and goes to the opener; it is never in a row.
            if (!home.Repositories().TryGetValue(press.RowId["repository/".Length..], out var folder)) return Refuse("host.refused.row");
            openFolder!(folder);
            return new Answer(row, null);
        }
        string? Field(string name) => press.Payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()) ? v.GetString() : null;
        // A pick is the id of one of the composer's own choices, never its display text.
        string? Picked(string name, string prefix) => Field(name) is { } id && id.StartsWith(prefix, StringComparison.Ordinal) && row.Children.Contains(id) ? id[prefix.Length..] : null;
        // What is missing is said by name, the pick or the field the form needs: never "everything".
        string? agent = null, name = null;
        var missing = row.Id switch
        {
            "composer/ask" => Picked("repo", "repository/") is null ? "host.refused.pick.repo" : Field("words") is null ? "host.refused.field.words" : null,
            "composer/repository" => Field("path") is null ? "host.refused.folder" : null,
            "composer/account" => (agent = Picked("agent", "choice/agent/")) is null ? "host.refused.pick.agent" : (name = Field("name")) is null ? "host.refused.field.name" : null,
            _ => "host.refused.row",
        };
        // A kind signed in by a key is not offered, and one named all the same is refused in words: the window takes no key.
        if (row.Id == "composer/account" && Field("agent") is { } named && units.Fleet.Known.Any(a => a.KeySigned && $"choice/agent/{a.Id.Value}" == named)) return Refuse("host.refused.key");
        if (missing is not null) return Refuse(missing);
        // Words no agent can take would open a session that waits for ever: refused here, naming the place where an account is added and signed in.
        if (row.Id == "composer/ask" && !units.Fleet.Known.Any(k => units.Accounts.Of(k.Id).Any(a => a.On && a.State is AccountState.Ready or AccountState.NearLimit))) return new Answer(null, new Words("host.refused.no-account", new Dictionary<string, string> { ["opens"] = "studio" }));
        string[] words = row.Id switch
        {
            "composer/ask" => ["open", Picked("repo", "repository/")!, Field("words")!],
            "composer/repository" => ["repo", "add", Field("name") ?? Verbs.NameOf(Field("path")!), Field("path")!],
            _ => press.Verb == "add-machine" ? ["account", "add", agent!, name!, "--machine"] : ["account", "add", agent!, name!],
        };
        try { await verbs.RunAsync(words[0], words[1..], press.By ?? Daoris.Kernel.Actor.Anonymous, ct); }
        catch (Refusal e) { return new Answer(null, new Words("host.refused", new Dictionary<string, string> { ["why"] = e.Message })); }
        return new Answer(feed.Find(row.Id) ?? throw new KeyNotFoundException(row.Id), null);
    }

    static Answer Refuse(string key) => new(null, new Words(key));

    /// <summary>Reads the repositories and the agents again and sends each row that differs from the last sent, with a higher version; a repository or an
    /// agent no longer there is removed.</summary>
    public void Refresh() => feed.Refresh();

    IReadOnlyList<Row> Build()
    {
        var repositories = home.Repositories().OrderBy(r => r.Key, StringComparer.Ordinal).Select(r =>
            new Row($"repository/{r.Key}", "repository", 0, Text.Written(r.Key), null, RowState.Idle, null, null, null, openFolder is null ? [] : [new Act(OpenFolder, new Words("host.act.open-folder"), false)], Seen("read"), [])).ToList();
        var agents = units.Fleet.Known.Where(a => !a.KeySigned).Select(a =>
            new Row($"choice/agent/{a.Id.Value}", "choice", 0, Text.Written(a.Id.Value), null, RowState.Idle, null, null, null, [], Seen("read"), [])).ToList();
        // What each composer takes: the act that sends, the field the words fill, and the one of its children to pick (named by the payload key it fills).
        // The account composer's other act sends the same words into the machine's own sign-in instead of a home of Daoris's own.
        Row Composer(string id, string verb, IReadOnlyList<Row> children, string field, int lines, string? pick = null, bool folder = false, IReadOnlyList<Act>? acts = null, string? hint = null, bool pickNames = false, bool required = false) =>
            new($"composer/{id}", ComposerKind, 0, Text.Of($"host.composer.{id}"), hint is null ? null : Text.Of(hint), RowState.Idle, null, null, null, acts ?? [], Seen("measured"), [.. children.Select(c => c.Id)], Shape.Form,
                Form: new FormSpec(new Act(verb, new Words($"host.act.{id}"), false), field, new Words(id == "account" ? "host.form.account-name" : $"host.form.{field}"), lines, pick, pick is null ? null : new Words($"host.form.pick.{pick}"), folder ? "path" : null, PickNames: pickNames, Required: required));
        return [Composer("ask", "ask", repositories, "words", 3, "repo", required: true), Composer("repository", "add", [], "name", 1, folder: true), Composer("account", "add", agents, "name", 1, "agent", pickNames: true, required: true, acts: [new Act("add-machine", new Words("host.act.account-machine"), false, true)], hint: "host.composer.account.hint"), .. repositories, .. agents];
    }

    Evidence Seen(string how) => new(how, start, null);
}
