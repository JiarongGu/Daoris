using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;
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
        await using var process = held.Start(new ProcessSpec(path, args, main, new Dictionary<string, string?>(), false, ""), "setup:doctrine");
        var lines = new List<string>();
        async Task Take(IAsyncEnumerable<string> from) { await foreach (var line in from) lock (lines) lines.Add(line); }
        var reading = Task.WhenAll(Take(process.Lines), Take(process.ErrorLines));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(Deadline);
        var end = DoctrineEnd.Late;
        try { end = await process.Exited.WaitAsync(deadline.Token) == 0 ? DoctrineEnd.Done : DoctrineEnd.Refused; await reading; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { await process.EndTreeAsync(); }
        static DoctrineFile? Named(string line) => line.Split(' ', 3) switch
        {
            ["write", var sha, var file] => new(file, sha),
            ["remove", ..] => new(line["remove ".Length..], null),
            _ => null,
        };
        lock (lines) return new(end, [.. lines.Select(Named).OfType<DoctrineFile>()], string.Join('\n', lines.Where(l => Named(l) is null)));
    }
}

/// <summary>Each registered repository's set-up as rows (`docs/rebuild/16-setup.md`): a setting row per value (kind `setup`, its source as its detail, its value in its
/// form, *Clear* where it is not the default), the plan (the Apply row, then the files, the casting rows, what stops it and what the owner accepts, kind `plan`) and
/// what Apply did (kind `step`). Every row names its repository by `Subject`. The owner's choices are a draft held here until Apply; nothing is written before.</summary>
sealed class SetupRows(Home home, Units units, IClock clock) : IRowSource
{
    public const string SetupKind = "setup";
    static readonly string[] Roles = ["builder", "reader", "supervisor"];
    static readonly string[] Picked = ["push", "doctrine"];

    readonly SemaphoreSlim reading = new(1, 1);
    readonly object gate = new();
    readonly List<Channel<RowChange>> watchers = [];
    readonly Dictionary<string, (string Content, Row Row)> known = [];
    readonly Dictionary<string, long> high = [];
    readonly Dictionary<string, Dictionary<string, string?>> drafts = [];
    readonly Dictionary<string, SetupPlan> plans = [];
    readonly Dictionary<string, IReadOnlyList<SetupStep>> outcomes = [];
    readonly DateTimeOffset start = clock.Now;

    public string Kind => SetupKind;

    static string Place(string repo) => $"machine/{repo}";

    public async IAsyncEnumerable<RowChange> Watch([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<RowChange>();
        await RefreshAsync(ct);
        List<Row> snapshot;
        lock (gate)
        {
            snapshot = [.. known.Values.Select(k => k.Row)];
            watchers.Add(channel);
        }
        try
        {
            foreach (var row in snapshot) yield return new Upserted(row);
            await foreach (var change in channel.Reader.ReadAllAsync(ct)) yield return change;
        }
        finally { lock (gate) watchers.Remove(channel); }
    }

    public async Task<Answer> PressAsync(Daoris.Kernel.Rows.Press press, CancellationToken ct)
    {
        Row? row;
        lock (gate) row = known.TryGetValue(press.RowId, out var found) ? found.Row : null;
        if (row is null || row.Subject is not { } repo) return Refuse("host.refused.row");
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
                if (press.Version is { } seen && seen != row.Version) return Refuse("work.refused.version");
                await ApplyAsync(repo, ct);
                break;
        }
        await RefreshAsync(ct);
        lock (gate) return known.TryGetValue(row.Id, out var now) ? new Answer(now.Row, null) : Refuse("host.refused.row");
    }

    static Answer Refuse(string key) => new(null, new Words(key));

    Dictionary<string, string?> Draft(string repo)
    {
        lock (gate) return drafts.TryGetValue(repo, out var draft) ? draft : drafts[repo] = [];
    }

    /// <summary>The repository's steps (Delivery's), then the casting: written when the commit was made or there was nothing to commit, skipped after a refusal.
    /// A fully applied draft is done with; one with a refusal stays, so the owner sees what is still to do.</summary>
    async Task ApplyAsync(string repo, CancellationToken ct)
    {
        if (!home.Repositories().TryGetValue(repo, out var main)) return;
        var draft = Draft(repo);
        SetupPlan shown;
        lock (gate) shown = plans[repo];
        var steps = (await units.Setup.ApplyAsync(new RepoId(repo), main, Declared(draft), shown, ct)).ToList();
        var cast = Roles.Where(r => draft.ContainsKey($"cast/{r}")).ToList();
        var landed = steps.First(s => s.Name == "commit").Outcome != StepOutcome.Refused && steps[0].Outcome == StepOutcome.Done;
        if (cast.Count == 0 || !landed) steps.Add(new SetupStep("casting", StepOutcome.Skipped));
        else
        {
            try
            {
                foreach (var role in cast)
                    units.Work.Cast(Place(repo), role, draft[$"cast/{role}"]?.Split('/')[0], draft[$"cast/{role}"]?.Split('/', 2)[1]);
                steps.Add(new SetupStep("casting", StepOutcome.Done));
            }
            catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                steps.Add(new SetupStep("casting", StepOutcome.Refused, new Words("host.refused", new Dictionary<string, string> { ["why"] = e.Message })));
            }
        }
        lock (gate)
        {
            outcomes[repo] = steps;
            if (steps.All(s => s.Outcome != StepOutcome.Refused)) draft.Clear();
        }
    }

    static Dictionary<string, string?> Declared(Dictionary<string, string?> draft) =>
        draft.Where(d => !d.Key.StartsWith("cast/", StringComparison.Ordinal)).ToDictionary();

    /// <summary>Reads every repository's set-up again (its declaration, the cast, the draft, the plan) and sends each row that differs, and the removal of each
    /// that went.</summary>
    public async Task RefreshAsync(CancellationToken ct)
    {
        await reading.WaitAsync(ct);
        try
        {
            var fresh = new List<Row>();
            foreach (var (repo, main) in home.Repositories())
                fresh.AddRange(await RowsOf(repo, main, ct));
            lock (gate)
            {
                foreach (var row in fresh) Send(row);
                foreach (var gone in known.Keys.Except(fresh.Select(r => r.Id)).ToList())
                {
                    known.Remove(gone);
                    high[gone] += 1;
                    foreach (var watcher in watchers) watcher.Writer.TryWrite(new Removed(gone, high[gone]));
                }
            }
        }
        finally { reading.Release(); }
    }

    void Send(Row fresh)
    {
        var content = JsonSerializer.Serialize(fresh);
        if (known.TryGetValue(fresh.Id, out var last) && last.Content == content) return;
        var version = high.TryGetValue(fresh.Id, out var seen) ? seen + 1 : start.ToUnixTimeMilliseconds();
        high[fresh.Id] = version;
        var row = fresh with { Version = version };
        known[row.Id] = (content, row);
        foreach (var watcher in watchers) watcher.Writer.TryWrite(new Upserted(row));
    }

    Row Make(string id, string kind, string repo, Text title, Text? detail = null, RowState state = RowState.Idle, IReadOnlyList<Act>? acts = null,
        IReadOnlyList<string>? children = null, Shape shape = Shape.Line, FormSpec? form = null) =>
        new(id, kind, 0, title, detail, state, null, null, null, acts ?? [], new Evidence("read", start, null), children ?? [], shape, repo, null, form);

    static Text Say(string key, params (string Name, string Value)[] args) => Text.Of(key, args.Length == 0 ? null : args.ToDictionary(a => a.Name, a => a.Value));

    async Task<List<Row>> RowsOf(string repo, string main, CancellationToken ct)
    {
        Dictionary<string, string?> draft;
        lock (gate) draft = new(Draft(repo));
        var plan = await units.Setup.PlanAsync(new RepoId(repo), main, Declared(draft), ct);
        lock (gate) plans[repo] = plan;
        var rows = new List<Row>();
        var clear = new[] { new Act("clear", new Words("host.setup.act.clear"), false) };
        FormSpec Form(string key, int lines, string value, bool pick) =>
            new(new Act("set", new Words("host.setup.act.set"), false), "value", new Words($"host.setup.key.{key}"), pick ? 0 : lines, pick ? "value" : null, pick ? new Words("host.setup.pick") : null, Initial: value);

        foreach (var choice in plan.Choices)
        {
            var id = $"setup/{repo}/{choice.Key}";
            var pick = Picked.Contains(choice.Key);
            var options = pick ? new[] { "yes", "no" }.Select(o => Make($"{id}/{o}", "choice", repo, Say($"host.setup.option.{o}"))).ToList() : [];
            rows.AddRange(options);
            var source = choice is { Key: "doctrine", Source: Source.Declared } ? "adopted" : choice.Source.ToString().ToLowerInvariant();
            rows.Add(Make(id, SetupKind, repo, Say($"host.setup.key.{choice.Key}"), Say($"host.setup.source.{source}"), acts: choice.Source == Source.Default ? [] : clear,
                children: [.. options.Select(o => o.Id)], shape: Shape.Setting, form: Form(choice.Key, choice.Key is "gates" or "generated" ? 4 : 1, pick ? $"{id}/{choice.Value}" : choice.Value, pick)));
        }

        // Who drives: each role's row at the repository's place, an agent with any of its accounts or one of them, among those that exist.
        var accounts = units.Accounts.List();
        var casts = new List<(string Role, string Before, string After)>();
        foreach (var role in Roles)
        {
            var id = $"setup/{repo}/cast/{role}";
            var seat = units.Work.Seat(role, Place(repo));
            var now = seat.Holder is { } h ? $"{h.Agent}/{h.Account}" : "";
            var chosen = draft.TryGetValue($"cast/{role}", out var wanted);
            var value = chosen ? wanted ?? "" : now;
            if (chosen && value != now) casts.Add((role, now, value));
            var options = units.Fleet.Known.Where(a => !a.KeySigned).SelectMany(a => new[] { Make($"{id}/{a.Id.Value}/any", "choice", repo, Say("host.setup.option.any", ("agent", a.Id.Value))) }
                .Concat(accounts.Where(c => c.Agent == a.Id).Select(c => Make($"{id}/{a.Id.Value}/{c.Id.Value}", "choice", repo, Say("host.setup.option.account", ("agent", a.Id.Value), ("name", c.Name)))))).ToList();
            rows.AddRange(options);
            var source = chosen && value != now ? Say("host.setup.source.chosen") : value.Length == 0 ? Say("host.setup.source.vacant")
                : seat.Own ? Say("host.setup.source.cast") : seat.Fresh ? Say("host.setup.source.default") : Say("host.setup.source.cast-wider", ("place", seat.Holder!.Place));
            rows.Add(Make(id, SetupKind, repo, Say($"host.setup.key.cast.{role}"), source, acts: seat.Own || chosen && value != now ? clear : [],
                children: [.. options.Select(o => o.Id)], shape: Shape.Setting, form: Form($"cast.{role}", 1, value.Length == 0 ? "" : $"{id}/{value}", true)));
        }

        // The settings in their order, as the children of one row the place reads them from.
        rows.Add(Make($"setup/{repo}", SetupKind, repo, Text.Written(repo), children: [.. rows.Where(r => r.Shape == Shape.Setting).Select(r => r.Id)], shape: Shape.Region));

        // The plan: the Apply row, then each file, each casting row, what stops it and what the owner accepts, in that order (their ids sort so).
        var changes = plan.Files.Count + casts.Count;
        var ready = plan.Stops.Count == 0 && changes > 0;
        var count = changes.ToString(CultureInfo.InvariantCulture);
        rows.Add(Make($"setup/{repo}/apply", SetupKind, repo,
            plan.Stops.Count > 0 ? Say("host.setup.plan.stopped", ("count", count), ("stops", plan.Stops.Count.ToString(CultureInfo.InvariantCulture)))
                : changes == 0 ? Say("host.setup.plan.nothing") : Say("host.setup.plan.ready", ("count", count)),
            state: plan.Stops.Count > 0 ? RowState.Failed : changes == 0 ? RowState.Done : RowState.Idle,
            acts: ready ? [new Act("apply", new Words("host.setup.act.apply"), true)] : []));
        var n = 0;
        string Next() => $"plan/{repo}/{n++:D3}";
        foreach (var file in plan.Files.Where(f => f.After is not null))
        {
            var id = Next();
            var texts = new List<Row>();
            if (file.Before is { } was) texts.Add(Make($"{id}/before", "plan", repo, Text.Written(was), Say("host.setup.before"), shape: Shape.Well));
            texts.Add(Make($"{id}/after", "plan", repo, Text.Written(file.After!), Say("host.setup.after"), shape: Shape.Well));
            rows.AddRange(texts);
            rows.Add(Make(id, "plan", repo, Say(file.Before is null ? "host.setup.file.new" : "host.setup.file.changed", ("path", file.Path)), children: [.. texts.Select(t => t.Id)], shape: Shape.Fold));
        }
        if (plan.Files.Where(f => f.After is null).Select(f => f.Path).ToList() is { Count: > 0 } written)   // the doctrine's files, as one list
        {
            var id = Next();
            rows.Add(Make($"{id}/files", "plan", repo, Text.Written(string.Join('\n', written)), shape: Shape.Well));
            rows.Add(Make(id, "plan", repo, Say("host.setup.file.doctrine", ("count", written.Count.ToString(CultureInfo.InvariantCulture))), children: [$"{id}/files"], shape: Shape.Fold));
        }
        foreach (var (role, before, after) in casts)
            rows.Add(Make(Next(), "plan", repo, Say("host.setup.cast.row", ("role", role), ("place", Place(repo)), ("before", Holder(before)), ("after", Holder(after)))));
        foreach (var stop in plan.Stops) rows.Add(Make(Next(), "plan", repo, new Text(stop, null), state: RowState.Failed));
        if (ready)
        {
            if (plan.Files.Count > 0) rows.Add(Make(Next(), "plan", repo, Say("host.setup.accept.commit", ("line", plan.Line)), Text.Written(Setup.Message)));
            if (plan.Files.Count > 0 && plan.Push) rows.Add(Make(Next(), "plan", repo, Say("host.setup.accept.push", ("line", plan.Line))));
            if (plan.Files.Any(f => f.After is null)) rows.Add(Make(Next(), "plan", repo, Say("host.setup.accept.doctrine")));
            if (casts.Count > 0) rows.Add(Make(Next(), "plan", repo, Say("host.setup.accept.casting")));
        }

        // What the last Apply did, a step a line.
        IReadOnlyList<SetupStep> steps;
        lock (gate) steps = outcomes.GetValueOrDefault(repo) ?? [];
        var s = 0;
        foreach (var step in steps)
        {
            rows.Add(Make($"step/{repo}/{s++:D2}", "step", repo, Say($"host.setup.step.{step.Name}"), step.Why is { } why ? new Text(why, null) : step.Outcome == StepOutcome.Skipped ? Say("host.setup.step.skipped") : null,
                step.Outcome switch { StepOutcome.Done => RowState.Done, StepOutcome.Refused => RowState.Failed, _ => RowState.Off }));
            if (step.Left is { Count: > 0 } left) rows.Add(Make($"step/{repo}/{s - 1:D2}-left", "step", repo, Say("host.setup.step.left", ("files", string.Join(", ", left)))));
        }
        return rows;
    }

    /// <summary>A cast value (`agent/account`) as the plan says it: the agent and the account's name, `any` as it is, a dash for vacant.</summary>
    string Holder(string value) => value.Split('/', 2) is [var agent, var account]
        ? $"{agent} · {(account == "any" ? "any" : units.Accounts.List().FirstOrDefault(a => a.Id.Value == account)?.Name ?? account)}" : "—";
}
