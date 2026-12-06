using System.Text.RegularExpressions;
using Daoris.Access;
using Daoris.Agents;
using Daoris.Kernel;
using Daoris.Lines;
using Daoris.Work;
using Outcome = Daoris.Kernel.Outcome;

namespace Daoris.Host;

/// <summary>What the presses of a caller holding `operate` do: each verb over the composed units; the facts a verb writes wake what they
/// make due. One that is refused says why; <paramref name="pressed"/> is told after each verb that is not a read.</summary>
sealed class Verbs(Home home, Units units, Action pressed)
{
    // The one rule for a repository's name, and the name a folder's own becomes under it.
    static readonly Regex Name = new("^[a-z0-9][a-z0-9._-]*$"), Unnamed = new("[^a-z0-9._-]+");

    /// <summary>A name from a folder's: what the rule does not allow becomes '-', and the ends lose '-', '.' and '_'.</summary>
    public static string NameOf(string path) => Unnamed.Replace(Path.GetFileName(path.TrimEnd('\\', '/')).ToLowerInvariant(), "-").Trim('-', '.', '_');

    /// <summary>Why `name` breaks the one rule for `what` ("a repository"), or null: what `repo add` refuses (the
    /// Daoris assistant's tools reach them through the verbs).</summary>
    internal static string? Misnamed(string name, string what) => Name.IsMatch(name) ? null : $"'{name}' is not {what} name (lower-case letters, digits, '.', '_' and '-')";

    /// <summary>Why `root` is not a git repository's root, or null.</summary>
    internal static string? Unrooted(string root) => Directory.Exists(Path.Combine(root, ".git")) || File.Exists(Path.Combine(root, ".git")) ? null : $"{root} is not the root of a git repository";

    /// <summary>The verbs, written once: the usage line and the refusal of another verb say them.</summary>
    public const string List = "repo add, account add|sign-in, agent update|rollback, open, answer, say, stop, hand-over, rows, policy set|remove, plugin add|on|off|update|accept, map refresh";

    /// <summary>One verb for one actor, the one the channel it came through was opened to: root's seat, or the anonymous pipe. An anonymous
    /// caller reads rows; every other verb is the seat's.</summary>
    public Task<string> RunAsync(string verb, string[] args, Actor by, CancellationToken ct) => Guarded(verb, by, async () =>
            (verb, args) switch
            {
                ("rows", _) => await RowsText.OfAsync(units.Sources, args.FirstOrDefault(), ct),
                ("repo", ["add", var name, var path]) => AddRepository(name, path),
                ("account", ["add", var agent]) => Tagged(AddAccount(agent, false)),
                ("account", ["add", var agent, "--machine"]) => Tagged(AddAccount(agent, true)),
                ("account", ["sign-in", var account]) => await SignInAsync(account, ct),
                ("agent", ["update", .. var rest]) => await UpdateAgentsAsync(rest, ct),
                ("agent", ["rollback", .. var rest]) when rest.Length <= 1 => await RollBackAgentsAsync(rest, ct),
                ("open", [var repo, var words]) => $"session {(await OpenAsync(repo, words, by, ct)).Session.Value}",
                ("answer", [var question, var yesNo, var words]) => await AnswerAsync(question, yesNo, words, by, ct),
                ("say", [var line, var words]) => await Done(units.Lines.SayAsync(new SessionId(line), words, Level.Ordinary, by, ct), "said"),
                ("stop", [var line, var why]) => await Done(units.Lines.StopAsync(new SessionId(line), why, by, ct), "stopped"),
                ("hand-over", [var line, var agent]) => await Done(units.Lines.HandOverAsync(new SessionId(line), new AgentId(agent), by, ct), "handed over"),
                ("policy", ["set", .. var statement]) => await SetPolicyAsync(statement, by, ct),
                ("policy", ["remove", .. var statement]) => await RemovePolicyAsync(statement, by, ct),
                ("map", ["refresh", .. var only]) when only.Length <= 1 => await RefreshedMapAsync(only, ct),
                ("plugin", ["add", var folder]) => Declared(units.Plugins.Add(folder, by)),
                ("plugin", ["on", var id]) => Declared(units.Plugins.Get(id) ?? throw new Refusal($"no plugin named {id} is installed")),
                ("plugin", ["on", var id, var digest]) => Switched(id, true, by, digest),
                ("plugin", ["off", var id]) => Switched(id, false, by),
                ("plugin", ["update", var id]) => Offered(id, units.Plugins.Update(id, by)),
                ("plugin", ["accept", var id, var digest]) => Said(units.Plugins.Accept(id, digest, by)),
                _ => throw new Refusal($"not a verb of the host: {verb} {string.Join(' ', args)}; the verbs are {List}"),
            });

    /// <summary>`open` as Home's composer sends it, under the same guard as the console's: the session they opened, which the window brings into view as its line.</summary>
    internal async Task<SessionId> OpenedAsync(string repo, string words, Actor by, CancellationToken ct) => (await Guarded("open", by, () => OpenAsync(repo, words, by, ct))).Session;

    /// <summary>A verb run for its actor: only the seat's but `rows`, a unit's refusal said as the host's, and what changed told once it ran.</summary>
    async Task<T> Guarded<T>(string verb, Actor by, Func<Task<T>> run)
    {
        if (verb != "rows" && !units.Work.Access.Holds(by, Acts.Operate))
            throw new Refusal($"refused: no permission for {Acts.Operate}, so not {verb}: type it at the console that runs the host; a caller of the command line is anonymous and may read rows");
        try
        {
            var result = await run();
            if (verb != "rows") pressed();
            return result;
        }
        catch (Exception e) when (e is WorkRefusedException or AccessRefusedException) { throw new Refusal(e.Message); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or KeyNotFoundException or Daoris.Copies.CopyRefusedException) { throw new Refusal(e.Message); }
    }

    static async Task<string> Done(Task task, string said)
    {
        await task;
        return said;
    }

    static string Said(Daoris.Plugins.PluginState p) => $"plugin {p.Id} {p.Version}, {(p.On ? "on" : "off")}";

    /// <summary>What `plugin add` and `plugin on` show: the plugin, what it declares (its command and each section's entries, with their declarations) and
    /// the digest that switches it on, so root grants only a surface they saw.</summary>
    string Declared(Daoris.Plugins.PluginState p)
    {
        var declared = units.Plugins.Installed(p.Id);
        return string.Join('\n', [$"{Said(p)}; it declares:", .. declared.Surface.OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => $"  {e.Key} {e.Value}"),
            $"switch it on with: plugin on {p.Id} {declared.Digest}"]);
    }

    string Switched(string id, bool on, Actor by, string? digest = null)
    {
        units.Plugins.Switch(id, on, by, digest);
        return Said(units.Plugins.Get(id)!);
    }

    /// <summary>An update applied, or the change it would make to the surface granted, with the press that accepts it.</summary>
    static string Offered(string id, Daoris.Plugins.PluginUpdate update) => update.Applied ? $"plugin {id} updated to {update.Version}"
        : string.Join('\n', [$"plugin {id} {update.Version} changes what it declares:", .. update.Changes, $"accept it with: plugin accept {id} {update.Digest}"]);

    internal void Pressed() => pressed();

    /// <summary>`map refresh [repository]`: the map read again now, where a line moved; what could not be read is said.</summary>
    async Task<string> RefreshedMapAsync(string[] only, CancellationToken ct)
    {
        if (only.Length == 1 && !home.Repositories().ContainsKey(only[0])) throw new Refusal($"no repository named {only[0]}");
        await units.RequestMap(only.Length == 1 ? new RepoId(only[0]) : null).WaitAsync(ct);
        IEnumerable<string> repos = only.Length == 1 ? only : home.Repositories().Keys.Order(StringComparer.Ordinal);
        var failed = repos.Select(name => (Name: name, Why: units.Map.Coverage(new RepoId(name))?.Failure)).Where(r => r.Why is not null).Select(r => $"{r.Name}: {r.Why}").ToArray();
        return failed.Length == 0 ? "map refreshed" : $"map refreshed; not read: {string.Join("; ", failed)}";
    }

    internal string AddRepository(string name, string path)
    {
        var root = Path.GetFullPath(path);
        if ((Misnamed(name, "a repository") ?? Unrooted(root)) is { } why) throw new Refusal(why);
        home.AddRepository(name, root);
        units.RefreshMap();   // the map reads the new repository
        return $"repository {name} at {root}";
    }

    /// <summary>An account of its own home under this home, signed in by `account sign-in`; with `--machine`, one that uses the agent's own sign-in on this
    /// machine (its own folder), whose `account sign-in` reads the agent's state there and opens a browser only where it is signed out. It has no name: its key is
    /// an id, and the console and the assistant know it by its kind and number (`claude-code #1`). Returns its id.</summary>
    internal string AddAccount(string agent, bool machine)
    {
        var folder = !machine ? home.Sub($"agents/homes/{Guid.NewGuid().ToString("N")[..8]}")
            : units.Accounts.MachineHomeOf(new AgentId(agent)) ?? throw new Refusal($"{agent} has no sign-in of the machine's own: add it without --machine and give it its key");
        return units.Accounts.Add(new AgentId(agent), folder).Value;
    }

    string Tagged(string id) => $"account {units.Accounts.Find(id)!.Tag} added";

    async Task<string> SignInAsync(string account, CancellationToken ct)
    {
        var found = units.Accounts.Find(account) ?? throw new Refusal($"no account {account}");
        var verdict = await units.AccountRows.SignInAsync(found.Id, ct);   // Agents judges it and words it, as it does for the window's press
        var said = RowsText.Say(verdict.Words);
        return verdict.SignedIn ? said : throw new Refusal(said);
    }

    /// <summary>`agent update [kind] [--version v]`: the seat's own press, never evaluated (root is not).</summary>
    async Task<string> UpdateAgentsAsync(string[] rest, CancellationToken ct)
    {
        var version = rest is [.., "--version", var named] ? named : null;
        var kinds = (version is null ? rest : rest[..^2]).ToArray();
        if (kinds.Length > 1 || kinds.Any(k => k.StartsWith("--")) || version is null && rest.Contains("--version"))
            throw new Refusal("agent update [kind] [--version <version>]");
        return await units.Updater.UpdateAsync(kinds.Length == 1 ? new AgentId(kinds[0]) : null, version, ct);
    }

    async Task<string> RollBackAgentsAsync(string[] rest, CancellationToken ct) =>
        await units.Updater.RollbackAsync(rest.Length == 1 ? new AgentId(rest[0]) : null, ct);

    /// <summary>`open`: root's words at a registered repository, said, then one session there by Work's one path, its line started at once (no question is asked and no agent runs before the builder's). The window's composer and the console read the session back.</summary>
    internal async Task<(SaidId Said, SessionId Session)> OpenAsync(string repo, string words, Actor by, CancellationToken ct)
    {
        if (!home.Repositories().ContainsKey(repo)) throw new Refusal($"no repository named {repo}");
        var said = await units.Work.SayAsync(words, by, ct);
        var opened = await units.Work.PartAsync(PartAsk.OfWords(new RepoId(repo), said, words), by, ct);
        return opened.Session is { } session ? (said, session) : throw new Refusal($"not opened: {(opened.Answered is { } no ? $"{no.Outcome}: {no.Words}" : "denied by a rule")}");   // a caller that is not root may be refused or asked
    }

    async Task<string> AnswerAsync(string question, string yesNo, string words, Actor by, CancellationToken ct)
    {
        var outcome = yesNo switch { "yes" => Outcome.Pass, "no" => Outcome.Refused, _ => throw new Refusal("answer yes or no") };
        await units.Work.AnswerAsync(new QuestionId(question), outcome, words, by, ct);
        return "answered";
    }

    const string PolicyUsage = "policy set [--role <role>] <act> <place> allow|deny|root|ask:<role> [paths...] | policy remove [--role <role>] <act> <place> [paths...]; an act is land, ask.part, * or run:<pattern>";

    /// <summary>A rule from the console, written at once as the actor given (root's at the console; her own through her tools, bound by the gate): an act (`land`, `ask.part`, `*` or `run:&lt;pattern&gt;`), its place, its effect and, for a
    /// landing, the paths it names. `--role` names the role the rule is for (any role where none).</summary>
    internal async Task<string> SetPolicyAsync(string[] words, Actor by, CancellationToken ct, bool granted = false)
    {
        var (role, rest) = Principal(words);
        if (rest is not [var action, var place, var effect, .. var paths]) throw new Refusal(PolicyUsage);
        var (kind, resolver) = effect.Split(':', 2) is [var k, var r] ? (k, r) : (effect, null);
        var (chosen, who) = (kind, resolver) switch { ("allow", null) => (Effect.Allow, null), ("deny", null) => (Effect.Deny, null), ("root", null) => (Effect.Ask, IReviews.Root), ("ask", not null) => (Effect.Ask, resolver), _ => throw new Refusal(PolicyUsage) };
        var (act, pattern) = Acted(action);
        await units.Work.Access.SetAsync(new Rule(role, act, pattern, place, paths.Length == 0 ? null : paths, chosen, who, default, ""), by, ct, granted);
        return $"set {action} at {place}: {effect}";
    }

    internal async Task<string> RemovePolicyAsync(string[] words, Actor by, CancellationToken ct, bool granted = false)
    {
        var (role, rest) = Principal(words);
        if (rest is not [var action, var place, .. var paths]) throw new Refusal(PolicyUsage);
        var (act, pattern) = Acted(action);
        await units.Work.Access.RemoveAsync(role, act, pattern, place, paths.Length == 0 ? null : paths, by, ct, granted);
        return $"removed {action} at {place}";
    }

    static (string Act, string? Pattern) Acted(string word) => word.StartsWith("run:", StringComparison.Ordinal) ? (Call.Run, word["run:".Length..]) : (word, null);

    static (string Role, string[] Tail) Principal(string[] words) => words is ["--role", var role, .. var rest] ? (role, rest) : ("*", words);
}
