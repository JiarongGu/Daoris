using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Drivers;
using Daoris.Kernel.Rows;

namespace Daoris.Host;

/// <summary>Root's three composers and what they pick from, as rows: `composer/ask` (children: the door `choice/assistant` first, which Views hears and puts to her session, then the registered repositories, kind `repository`, which this
/// source also publishes from `repositories.json`), `composer/repository` and `composer/account`, the provider list (shape Providers; children: a `provider/<agent>` row for each agent the window
/// can add with its name, what it is, where its adapter stands (not installed, installing, installed with its version, updating) and its acts: *Install* until it is
/// installed, then *Sign in* and, where the agent keeps one, *Use this machine's own sign-in*, and *Update*; while a job runs, *Cancel*; no name is asked).
/// A press with its words as payload (a pick as the id of the choice row) runs the very verb of the command line (`open`, `repo add`, `account add --machine`) through
/// <see cref="Verbs"/> as root, so the host stays the one place each is judged; a refusal comes back as its words. Views has already refused any press that
/// is not root's.</summary>
sealed class RootRows : IRowSource
{
    public const string ComposerKind = "composer", OpenFolder = "open-folder", AssistantChoice = "choice/assistant";

    readonly Home home;
    readonly Units units;
    readonly Verbs verbs;
    readonly Action<string>? openFolder;
    readonly DateTimeOffset start;
    readonly RowFeed feed;

    public RootRows(Home home, Units units, Verbs verbs, TimeProvider clock, Action<string>? openFolder = null)
    {
        (this.home, this.units, this.verbs, this.openFolder, start) = (home, units, verbs, openFolder, clock.GetUtcNow());
        feed = new(start.ToUnixTimeMilliseconds(), Build);
        units.Jobs.Changed += Refresh;   // an install or update started, ended or failed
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
        var missing = row.Id switch
        {
            "composer/ask" => Picked("repo", "repository/") is null ? "host.refused.pick.repo" : Field("words") is null ? "host.refused.field.words" : null,
            "composer/repository" => Field("path") is null ? "host.refused.folder" : null,
            var provider when provider.StartsWith("provider/", StringComparison.Ordinal) => row.Form is null || press.Verb != "sign-in" ? null
                : Field("key") is null ? "host.refused.field.key" : Picked("model", $"{provider}/model/") is null ? "host.refused.pick.model" : null,
            _ => "host.refused.row",
        };
        if (missing is not null) return Refuse(missing);
        // Words no agent can take would open a session that waits for ever: refused here, naming the place where an account is added and signed in.
        if (row.Id == "composer/ask" && !units.Fleet.Known.Any(k => units.Accounts.Of(k.Id).Any(a => a.On && a.State is AccountState.Ready or AccountState.NearLimit))) return new Answer(null, new Words("host.refused.no-account", new Dictionary<string, string> { ["opens"] = "settings/accounts" }));
        if (row.Id.StartsWith("provider/", StringComparison.Ordinal))
        {
            var kind = row.Id["provider/".Length..];
            if (press.Verb is "install" or "update" or "cancel-install")
            {
                // The toolchain's own update of the kind, run here and shown on the row (progress, its version, its failure in words); a sign-in never installs.
                try
                {
                    if (press.Verb == "cancel-install") await units.Jobs.CancelAsync(new AgentId(kind));
                    else _ = units.Jobs.Start(new AgentId(kind), press.Verb == "update");
                }
                catch (ArgumentException e) { return new Answer(null, new Words("host.refused", new Dictionary<string, string> { ["why"] = e.Message })); }
                return new Answer(feed.Find(row.Id) ?? throw new KeyNotFoundException(row.Id), null);
            }
            // The account is added with no name (the verb's own writer) and signed in by the id the add returned (its card shows the steps, and the sign-in runs on).
            string made;
            try
            {
                var added = new AccountId(verbs.AddAccount(kind, press.Verb == "use-machine"));
                made = added.Value;
                if (row.Form is not null) units.Accounts.GiveKey(added, Field("key")!, Picked("model", $"{row.Id}/model/")!);   // the key is sealed in Daoris's own store, never a home, a log or a row
                verbs.Pressed();
                if (units.Fleet.Installed(new AgentId(kind))) await units.AccountRows.StartSignInAsync(added);   // the row offered this only once installed; a stale press leaves a card that says it is not installed
            }
            catch (Exception e) when (e is Refusal or ArgumentException) { return new Answer(null, new Words("host.refused", new Dictionary<string, string> { ["why"] = e.Message })); }
            return new Answer(feed.Find(row.Id) ?? throw new KeyNotFoundException(row.Id), null) { Made = made };
        }
        string[] words = row.Id switch
        {
            "composer/ask" => ["open", Picked("repo", "repository/")!, Field("words")!],
            _ => ["repo", "add", Field("name") ?? Verbs.NameOf(Field("path")!), Field("path")!],
        };
        var by = press.By ?? Daoris.Kernel.Actor.Anonymous;
        string shown;   // what the press made, which the window brings into view
        try
        {
            if (row.Id == "composer/ask") shown = $"session/{(await verbs.OpenedAsync(words[1], words[2], by, ct)).Value}";   // the session the words opened, which the window opens
            else { await verbs.RunAsync(words[0], words[1..], by, ct); shown = $"repository/{words[2]}"; }
        }
        catch (Refusal e) { return new Answer(null, new Words("host.refused", new Dictionary<string, string> { ["why"] = e.Message })); }
        return new Answer(feed.Find(row.Id) ?? throw new KeyNotFoundException(row.Id), null) { Made = shown };
    }

    static Answer Refuse(string key) => new(null, new Words(key));

    /// <summary>Reads the repositories and the agents again and sends each row that differs from the last sent, with a higher version; a repository or an
    /// agent no longer there is removed.</summary>
    public void Refresh() => feed.Refresh();

    IReadOnlyList<Row> Build()
    {
        var repositories = home.Repositories().OrderBy(r => r.Key, StringComparer.Ordinal).Select(r =>
            new Row($"repository/{r.Key}", "repository", 0, Text.Written(r.Key), null, RowState.Idle, null, null, null, openFolder is null ? [] : [new RowAction(OpenFolder, new Words("host.act.open-folder"), false)], Seen("read"), [])).ToList();
        var providers = units.Fleet.Known.Select(a => ProviderRow(a)).ToList();
        // A provider whose key the owner pastes picks the model the key is checked against among choices of its own.
        var models = units.Fleet.Known.Where(a => a.TakesKey).SelectMany(a => a.Models.Select(m =>
            new Row($"provider/{a.Id.Value}/model/{m}", "choice", 0, Text.Written(m), null, RowState.Idle, null, null, null, [], Seen("read"), []))).ToList();
        // What each composer takes: the act that sends, the field the words fill, and the one of its children to pick (named by the payload key it fills).
        Row Composer(string id, string verb, IReadOnlyList<Row> children, string field, int lines, string? pick = null, bool folder = false, bool required = false) =>
            new($"composer/{id}", ComposerKind, 0, Text.Of($"host.composer.{id}"), null, RowState.Idle, null, null, null, [], Seen("measured"), [.. children.Select(c => c.Id)], Shape.Form,
                Form: new FormSpec(new RowAction(verb, new Words($"host.act.{id}"), false), field, new Words($"host.form.{field}"), lines, pick, pick is null ? null : new Words($"host.form.pick.{pick}"), folder ? "path" : null, Required: required));
        var assistant = new Row(AssistantChoice, "choice", 0, Text.Of("host.choice.assistant"), null, RowState.Idle, null, null, null, [], Seen("measured"), []);   // the first door of an ask: her session, where no repository is named
        return [Composer("ask", "ask", [assistant, .. repositories], "words", 3, "repo", required: true), assistant, Composer("repository", "add", [], "name", 1, folder: true), new Row("composer/account", ComposerKind, 0, Text.Of("host.composer.account"), Text.Of("host.composer.account.hint"), RowState.Idle, null, null, null, [], Seen("measured"), [.. providers.Select(c => c.Id)], Shape.Providers), .. repositories, .. providers, .. models];
    }

    // One provider as the list shows it: install first, then sign in. A job under way says what it does and offers its cancel; one that failed says so and the act that tries again stands.
    Row ProviderRow(AgentInfo a)
    {
        var job = units.Jobs.Of(a.Id);
        var installed = units.Fleet.Installed(a.Id);
        var working = job is { Failed: null };
        RowAction Offer(string verb, string? tip = null) => new(verb, new Words($"host.act.provider.{verb}"), false, Tip: tip is null ? null : new Words(tip));
        // Installed, a kind whose key the owner pastes signs in through a form: the key, confidential (masked, never shown back, emptied however the send ends), and the model it is
        // checked against. Its send is its one Sign in: the row's acts beside the form are drawn as buttons too, so they hold no second.
        var keyed = a.TakesKey && installed && !working;
        List<RowAction> acts = working ? [Offer("cancel-install")] : !installed ? [Offer("install")]
            : [.. keyed ? Array.Empty<RowAction>() : [Offer("sign-in")], .. a.OwnSignIn ? [Offer("use-machine", "host.tip.provider.use-machine")] : Array.Empty<RowAction>(), Offer("update")];
        return new Row($"provider/{a.Id.Value}", "provider", 0, new Text(Providers.Name(a.Id), null), new Text(Providers.About(a.Id), null),
            working ? RowState.Working : job?.Failed is not null ? RowState.Failed : RowState.Idle, new Text(Providers.State(units.Jobs.VersionOf(a.Id), job), null), working ? job!.Began : null, null, acts, Seen("read"),
            keyed ? [.. a.Models.Select(m => $"provider/{a.Id.Value}/model/{m}")] : [],
            Form: keyed ? new FormSpec(Offer("sign-in"), "key", new Words("host.form.key"), 1, "model", new Words("host.form.pick.model"), Confidential: true, Required: true) : null);
    }

    Evidence Seen(string how) => new(how, start, null);
}
