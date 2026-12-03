using System.Globalization;
using System.Text.Json;
using Daoris.Delivery;
using Daoris.Kernel;
using Daoris.Kernel.Rows;

namespace Daoris.Host;

/// <summary>The doctrine command shipped with Daoris (`doctrine/` beside the host), run in a repository's main checkout as a held process with a deadline.</summary>
sealed class DoctrineCommand(HeldProcesses held, string? program = null) : IDoctrine
{
    static readonly TimeSpan Deadline = TimeSpan.FromMinutes(2);
    readonly string path = program ?? Path.Combine(AppContext.BaseDirectory, "doctrine", OperatingSystem.IsWindows() ? "daoris.exe" : "daoris");

    public Task<DoctrineSaid> PlanAsync(string main, CancellationToken ct) => RunAsync(main, ["apply", "--plan"], ct);

    public Task<DoctrineSaid> ApplyAsync(string main, CancellationToken ct) => RunAsync(main, ["apply"], ct);

    /// <summary>The command's lines: `write <digest> <path>` and `remove <path>` name its files, the rest are its own words. A run past its deadline is
    /// stopped, with the files it named by then.</summary>
    async Task<DoctrineSaid> RunAsync(string main, string[] args, CancellationToken ct)
    {
        if (!File.Exists(path)) return new(DoctrineEnd.Missing, [], path);
        var lines = new List<string>();
        var code = await held.RunAsync(new ProcessSpec(path, args, main, new Dictionary<string, string?>(), false, ""), "setup:doctrine", Deadline, line => { lock (lines) lines.Add(line); }, ct);
        var end = code is null ? DoctrineEnd.Late : code == 0 ? DoctrineEnd.Done : DoctrineEnd.Refused;
        static DoctrineFile? Named(string line) => line.Split(' ', 3) switch
        {
            ["write", var sha, var file] => new(file, sha),
            ["remove", ..] => new(line["remove ".Length..], null),
            _ => null,
        };
        lock (lines) return new(end, [.. lines.Select(Named).OfType<DoctrineFile>()], string.Join('\n', lines.Where(l => Named(l) is null)));
    }
}

/// <summary>Each registered repository's set-up as rows (`docs/rebuild/16-setup.md`), drawn from Delivery's plan, which judges it: a setting row per value
/// (kind `setup`, its source as its detail, its value in its form, *Clear* where the plan says it sets something back), the plan (kind `plan`: the Apply row,
/// then each change, what stops it and what the owner accepts, each by its `Class`) and what Apply did (kind `step`). Every row names its repository by
/// `Subject`. The owner's choices are a draft held here until Apply; nothing is written before. One reading at a time: a refresh and an Apply never overlap,
/// and a repository's plan is read again only where its draft, its checkout or its casting moved.</summary>
sealed class SetupRows(Home home, Units units, IClock clock, Action<string> log) : IRowSource
{
    public const string SetupKind = "setup";
    static readonly string[] Picked = ["push", "reader", "doctrine"];

    readonly SemaphoreSlim reading = new(1, 1);
    readonly RowFeed feed = new(clock.Now.ToUnixTimeMilliseconds());   // given the rows read outside its lock: a plan is read from git
    readonly Dictionary<string, Dictionary<string, string?>> drafts = [];
    readonly Dictionary<string, (string Read, SetupPlan Plan)> plans = [];
    readonly Dictionary<string, IReadOnlyList<SetupStep>> outcomes = [];
    readonly DateTimeOffset start = clock.Now;

    public string Kind => SetupKind;

    /// <summary>Raised once a press is judged and its repository read again (an Apply moves what *Get started* reads); a handler must not block.</summary>
    internal event Action? Pressed;

    public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        await RefreshAsync(ct);
        await foreach (var change in feed.Watch(ct)) yield return change;
    }

    /// <summary>`set` and `clear` change the draft; `apply` takes the version of the Apply row the page drew, whose content carries the plan's digest, and
    /// Delivery refuses an Apply whose plan, read again, has another.</summary>
    public async Task<Answer> PressAsync(Daoris.Kernel.Rows.Press press, CancellationToken ct)
    {
        // A caller that is not root is decided first, outside the reading lock (a card may wait): `configure` at the repository's place, and for what writes the declaration a landing too. An apply is then applied
        // only if the plan is the one its card showed.
        string? expected = null;
        if (press.By is { } by && !units.Work.Access.IsRoot(by) && press.Verb is "set" or "apply" && feed.Find(press.RowId) is { Subject: { } named })
        {
            var (key0, applying) = (press.RowId[$"setup/{named}/".Length..], press.Verb == "apply");
            if (applying) await RefreshAsync(ct);   // the plan as it reads now
            expected = applying ? Digest(named) : null;
            if (await Deciding.ActAsync(units.Work, Acts.Configure, named, $"{press.Verb} {key0}", applying ? PlanText(named) : null, applying || key0 == "checks", by, null, ct) is { } why)
                return new Answer(null, new Words("host.refused.configure", new Dictionary<string, string> { ["why"] = why }));
        }
        await reading.WaitAsync(ct);
        try
        {
            if (feed.Find(press.RowId) is not { Subject: { } repo } row) return Refuse("host.refused.row");
            if (!row.Offers(press.Verb)) return Refuse("host.refused.verb");
            var key = press.RowId[$"setup/{repo}/".Length..];
            string? value = press.Payload is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            switch (press.Verb)
            {
                case "set" when value is null: return Refuse("host.refused.payload");
                case "set" when row.Form?.Pick is not null:
                    if (!row.Children.Contains(value)) return Refuse("host.refused.payload");
                    Draft(repo)[key] = value[(row.Id.Length + 1)..];   // a pick is the id of one of the row's own options
                    break;
                case "set": Draft(repo)[key] = value; break;
                case "clear": Draft(repo)[key] = null; break;
                case "apply":
                    if (expected is not null && Digest(repo) != expected) return Refuse("host.refused.plan-changed");
                    if (press.Version != row.Version || !home.Repositories().TryGetValue(repo, out var main)) return Refuse("work.refused.version");
                    var draft = Draft(repo);
                    var steps = await units.Setup.ApplyAsync(new RepoId(repo), main, new Dictionary<string, string?>(draft), plans[repo].Plan.Digest, ct);
                    lock (feed.Gate)
                    {
                        outcomes[repo] = steps;
                        if (steps.All(s => s.Outcome != StepOutcome.Refused)) draft.Clear();   // a refused Apply keeps the draft, so the owner sees what is still to do
                    }
                    plans.Remove(repo);
                    break;
            }
            await ReadAsync(ct);
            Pressed?.Invoke();
            return feed.Find(row.Id) is { } now ? new Answer(now, null) : Refuse("host.refused.row");
        }
        finally { reading.Release(); }
    }

    string? Digest(string repo) => plans.TryGetValue(repo, out var p) ? p.Plan.Digest : null;

    /// <summary>The plan an apply would write, each change said in English for a card.</summary>
    internal string? PlanText(string repo)
    {
        static string Plain(Text t) => t.Words is { } w ? RowsText.Say(w) : t.Authored ?? "";
        return feed.Find($"setup/{repo}/apply") is { } row ? string.Join('\n', row.Children.Select(c => feed.Find(c)).OfType<Row>().Select(r => Plain(r.Title))) : null;
    }

    static Answer Refuse(string key) => new(null, new Words(key));

    /// <summary>A row as last sent, or null: what the Daoris assistant reads a setting for its tools.</summary>
    internal Row? Shown(string id) => feed.Find(id);

    /// <summary>What the last Apply of a repository did, step by step.</summary>
    internal IReadOnlyList<SetupStep> Applied(string repo)
    {
        lock (feed.Gate) return outcomes.GetValueOrDefault(repo) ?? [];
    }

    Dictionary<string, string?> Draft(string repo)
    {
        lock (feed.Gate) return drafts.TryGetValue(repo, out var draft) ? draft : drafts[repo] = [];
    }

    /// <summary>Reads each repository's set-up again where it moved, and sends each row that differs, and the removal of each that went.</summary>
    public async Task RefreshAsync(CancellationToken ct)
    {
        await reading.WaitAsync(ct);
        try { await ReadAsync(ct); }
        finally { reading.Release(); }
    }

    /// <summary>Under the reading lock. A repository whose plan cannot be read keeps its rows, and its Apply row says why.</summary>
    async Task ReadAsync(CancellationToken ct)
    {
        var fresh = new List<Row>();
        foreach (var (repo, main) in home.Repositories())
        {
            try
            {
                Dictionary<string, string?> draft;
                lock (feed.Gate) draft = new(Draft(repo));
                var read = units.Setup.Stamp(new RepoId(repo), main) + "\n" + JsonSerializer.Serialize(draft);
                if (!plans.TryGetValue(repo, out var held) || held.Read != read) plans[repo] = held = (read, await units.Setup.PlanAsync(new RepoId(repo), main, draft, ct));
                fresh.AddRange(RowsOf(repo, held.Plan));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log($"setup: {repo}: {e.Message}");
                plans.Remove(repo);
                fresh.AddRange(feed.Rows.Select(r => r with { Version = 0 }).Where(r => r.Subject == repo && r.Id != $"setup/{repo}/apply"));   // as drawn, so they are not sent again
                fresh.Add(Make($"setup/{repo}/apply", "setup", repo, Say("host.setup.plan.unread", ("why", e.Message)), state: RowState.Failed, shape: Shape.Item));
            }
        }
        // A row is sent again only where it changed; the Apply row's content carries the plan's digest, so its version moves with the plan it applies.
        feed.Apply(fresh, row => RowFeed.Content(row) + (row.Id.EndsWith("/apply", StringComparison.Ordinal) && plans.TryGetValue(row.Subject!, out var held) ? held.Plan.Digest : ""));
    }

    Row Make(string id, string kind, string repo, Text title, Text? detail = null, RowState state = RowState.Idle, IReadOnlyList<Act>? acts = null,
        IReadOnlyList<string>? children = null, Shape shape = Shape.Line, FormSpec? form = null, string? @class = null) =>
        new(id, kind, 0, title, detail, state, null, null, null, acts ?? [], new Evidence("read", start, null), children ?? [], shape, repo, null, form, @class);

    static Text Say(string key, params (string Name, string Value)[] args) => Text.Of(key, args.Length == 0 ? null : args.ToDictionary(a => a.Name, a => a.Value));

    /// <summary>The rows of one repository's plan, as the plan says: nothing here judges.</summary>
    List<Row> RowsOf(string repo, SetupPlan plan)
    {
        var rows = new List<Row>();
        var clear = new[] { new Act("clear", new Words("host.setup.act.clear"), false) };
        foreach (var choice in plan.Choices)
        {
            var id = $"setup/{repo}/{choice.Key}";
            var role = choice.Key.StartsWith("cast/", StringComparison.Ordinal) ? choice.Key["cast/".Length..] : null;
            var options = role is not null ? CastOptions(id, repo)
                : choice.Key.StartsWith("mode/", StringComparison.Ordinal) ? [.. CastRoles.Modes.Select(o => Make($"{id}/{o}", "choice", repo, Say($"mode.{o}")))]
                : Picked.Contains(choice.Key) ? [.. (choice.Fixed ? [choice.Value] : new[] { "yes", "no" }).Select(o => Make($"{id}/{o}", "choice", repo, Say($"host.setup.option.{o}")))]
                : new List<Row>();
            rows.AddRange(options);
            var pick = role is not null || options.Count > 0;
            var form = new FormSpec(new Act("set", new Words("host.setup.act.set"), false), "value", new Words(role is null ? $"host.setup.key.{choice.Key.Replace('/', '.')}" : $"host.setup.key.cast.{role}"),
                pick ? 0 : choice.Key is "checks" or "generated" ? 4 : 1, pick ? "value" : null, pick ? new Words("host.setup.pick") : null, Initial: pick ? (choice.Value.Length == 0 ? "" : $"{id}/{choice.Value}") : choice.Value);
            rows.Add(Make(id, SetupKind, repo, Say(form.FieldLabel.Key), SourceOf(choice, plan.Place), acts: choice.Clears ? clear : [], children: [.. options.Select(o => o.Id)], shape: Shape.Setting, form: form));
        }
        // The settings in their order, as the children of one row the place reads them from.
        rows.Add(Make($"setup/{repo}", SetupKind, repo, Text.Written(repo), children: [.. rows.Where(r => r.Shape == Shape.Setting).Select(r => r.Id)], shape: Shape.Region));

        // The changes, each a row the plan's section counts; then what stops it and what the owner accepts; the ids sort in that order.
        var n = 0;
        string Next() => $"plan/{repo}/{n++:D3}";
        var changes = new List<Row>();
        foreach (var file in plan.Files.Where(f => f.After is not null))
        {
            var id = Next();
            if (file.Before is { } was) rows.Add(Make($"{id}/before", "plan", repo, Text.Written(was), Say("host.setup.before"), shape: Shape.Well));
            rows.Add(Make($"{id}/after", "plan", repo, Text.Written(file.After!), Say("host.setup.after"), shape: Shape.Well));
            changes.Add(Make(id, "plan", repo, Say(file.Before is null ? "host.setup.file.new" : "host.setup.file.changed", ("path", file.Path)),
                children: file.Before is null ? [$"{id}/after"] : [$"{id}/before", $"{id}/after"], shape: Shape.Fold, state: RowState.Todo, @class: "change"));
        }
        if (plan.Files.Where(f => f.After is null).Select(f => f.Path).ToList() is { Count: > 0 } written)   // the doctrine's files, as one list
        {
            var id = Next();
            rows.Add(Make($"{id}/files", "plan", repo, Text.Written(string.Join('\n', written)), shape: Shape.Well));
            changes.Add(Make(id, "plan", repo, Say("host.setup.file.doctrine", ("count", written.Count.ToString(CultureInfo.InvariantCulture))), children: [$"{id}/files"], shape: Shape.Fold, state: RowState.Todo, @class: "change"));
        }
        foreach (var change in plan.Casts)   // the role and the place said in the reader's language, never by their ids; a mode that changes is a line of its own
        {
            if (change.Removes || change.After is not { } after || change.Before is null || after with { Mode = change.Before.Mode } != change.Before)
                changes.Add(Make(Next(), "plan", repo, Parted(Holder($"host.setup.cast.to", change.After), ("role", Wording.Role(change.Role)), ("place", Wording.Place(plan.Place))),
                    Holder("host.setup.cast.was", change.Before), shape: Shape.Item, state: RowState.Todo, @class: "change"));
            if (!change.Removes && change.After is { } moded && moded.Mode != (change.Before?.Mode ?? "own"))
                changes.Add(Make(Next(), "plan", repo, Parted(Say("host.setup.mode.to"), ("role", Wording.Role(change.Role)), ("mode", new Words($"mode.{moded.Mode}"))),
                    shape: Shape.Item, state: RowState.Todo, @class: "change"));
        }
        rows.AddRange(changes);
        foreach (var warn in plan.Warns) rows.Add(Make(Next(), "plan", repo, new Text(warn, null), shape: Shape.Item, @class: "warn"));
        foreach (var stop in plan.Stops) rows.Add(Make(Next(), "plan", repo, new Text(stop, null), state: RowState.Failed, shape: Shape.Item, @class: "stop"));
        if (plan.Ready)
        {
            if (plan.Files.Count > 0) rows.Add(Make(Next(), "plan", repo, Say("host.setup.accept.commit", ("line", plan.Line), ("author", plan.Author ?? "")), Text.Written(plan.Message), shape: Shape.Item, state: RowState.Todo, @class: "accept"));
            if (plan.Files.Count > 0 && plan.Push) rows.Add(Make(Next(), "plan", repo, Say("host.setup.accept.push", ("line", plan.Line)), shape: Shape.Item, state: RowState.Todo, @class: "accept"));
            if (plan.Files.Any(f => f.After is null)) rows.Add(Make(Next(), "plan", repo, Say("host.setup.accept.doctrine"), shape: Shape.Item, state: RowState.Todo, @class: "accept"));
            if (plan.Casts.Count > 0) rows.Add(Make(Next(), "plan", repo, Say("host.setup.accept.casting"), shape: Shape.Item, state: RowState.Todo, @class: "accept"));
        }
        // The row that applies it, counting the changes as the plan's section does.
        var count = changes.Count.ToString(CultureInfo.InvariantCulture);
        rows.Add(Make($"setup/{repo}/apply", SetupKind, repo,
            plan.Stops.Count > 0 ? Say("host.setup.plan.stopped", ("count", count), ("stops", plan.Stops.Count.ToString(CultureInfo.InvariantCulture)))
                : changes.Count == 0 ? Say("host.setup.plan.nothing") : Say("host.setup.plan.ready", ("count", count)),
            state: plan.Stops.Count > 0 ? RowState.Failed : changes.Count == 0 ? RowState.Done : RowState.Todo, shape: Shape.Item,
            acts: plan.Ready ? [new Act("apply", new Words("host.setup.act.apply"), true)] : []));

        // What the last Apply did, a step a line, and the files it left as they were.
        IReadOnlyList<SetupStep> steps;
        lock (feed.Gate) steps = outcomes.GetValueOrDefault(repo) ?? [];
        var s = 0;
        foreach (var step in steps)
        {
            var id = $"step/{repo}/{s++:D2}";
            rows.Add(Make(id, "step", repo, Say($"host.setup.step.{step.Name}"), step.Why is { } why ? new Text(why, null) : step.Outcome == StepOutcome.Skipped ? Say("host.setup.step.skipped") : null,
                step.Outcome switch { StepOutcome.Done => RowState.Done, StepOutcome.Refused => RowState.Failed, _ => RowState.Idle }));   // a skipped step says so once, with no mark
            if (step.Left is { Count: > 0 } left) rows.Add(Make($"{id}-left", "step", repo, Say("host.setup.step.left", ("files", string.Join(", ", left))), shape: Shape.Item));
        }
        return rows;
    }

    /// <summary>Where a value comes from, in words.</summary>
    static Text SourceOf(Choice choice, string place) => choice switch
    {
        { Key: "doctrine", Source: Source.Declared } => Say("host.setup.source.adopted"),
        { Source: Source.Cast } when choice.At != place => Parted(Say("host.setup.source.cast-wider"), ("place", Wording.Place(choice.At!))),
        { Source: Source.Default, Value: "" } when choice.Key.StartsWith("cast/", StringComparison.Ordinal) => Say("host.setup.source.vacant"),
        _ => Say($"host.setup.source.{choice.Source.ToString().ToLowerInvariant()}"),
    };

    /// <summary>Who a role may be cast to: each agent the window can sign in, with any of its accounts or one of them.</summary>
    List<Row> CastOptions(string id, string repo)
    {
        var accounts = units.Accounts.List();
        return [.. units.Fleet.Known.Where(a => !a.KeySigned).SelectMany(a => new[] { Make($"{id}/{a.Id.Value}/any", "choice", repo, Say("host.setup.option.any", ("agent", a.Id.Value))) }
            .Concat(accounts.Where(c => c.Agent == a.Id).Select(c => Make($"{id}/{a.Id.Value}/{c.Id.Value}", "choice", repo, Say("host.setup.option.account", ("agent", a.Id.Value), ("name", c.Name))))))];
    }

    /// <summary>Words with parts said in the reader's language (a role, a place) beside their arguments, made new so the depth of their parts is checked.</summary>
    internal static Text Parted(Text text, params (string Name, Words Part)[] parts) => new(new Words(text.Words!.Key, text.Words.Args, parts.ToDictionary(p => p.Name, p => p.Part)), null);

    /// <summary>A holder in words, by what it is: an agent with one account, with any, or nobody.</summary>
    Text Holder(string key, Seat? holder, params (string Name, string Value)[] args) => holder switch
    {
        null => Say($"{key}.vacant", args),
        { Account: "any" } => Say($"{key}.any", [.. args, ("agent", holder.Agent)]),
        _ => Say($"{key}.account", [.. args, ("agent", holder.Agent), ("name", units.Accounts.List().FirstOrDefault(a => a.Id.Value == holder.Account)?.Name ?? holder.Account)]),
    };
}
