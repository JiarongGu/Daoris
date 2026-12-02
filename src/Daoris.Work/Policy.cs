using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Kernel;

namespace Daoris.Work;

/// <summary>The record: the rows that class Daoris's own acts, and the rules of the one ruler for permission asks (none written: the seeds).</summary>
sealed record RiskFile(int Revision, IReadOnlyList<RiskRow>? Rows, IReadOnlyList<AskRule>? Rules = null);
sealed record RiskFact(string Type, string? Kind = null, string? Place = null, string? Actor = null, string? Class = null, string? Rule = null,
    int Revision = 0, string? Proposal = null, string? Digest = null, string? By = null);
/// <summary>One thing the owner picked: the row at a kind, place and paths the proposal sets (null clears it). A proposal's picks are what it changes, kept apart from the rows it
/// would leave, so a record that moved since is not reverted by it.</summary>
sealed record RiskPick(string Kind, string Place, RiskRow? Row, IReadOnlyList<string>? Paths = null)
{
    public bool Is(string kind, string place, IReadOnlyList<string>? paths) => (Kind, Place) == (kind, place) && (Paths ?? []).SequenceEqual(paths ?? []);
}
/// <summary>The proposals log: `proposed` (its rows, the record's revision it was made on and its picks), then `declined`, `withdrawn` or `accepted` closes it.</summary>
sealed record PolicyFact(string Type, string Id, string Digest = "", IReadOnlyList<RiskRow>? Rows = null, int BaseRevision = 0, IReadOnlyList<RiskPick>? Picks = null);
/// <summary>The newest proposal not yet closed, with when it was made.</summary>
sealed record OpenProposal(Proposal Proposal, DateTimeOffset At, IReadOnlyList<RiskPick> Picks);

/// <summary>The one judge. The record is `risk.json` in the home, held in memory while the file is as it was read. Daoris's own acts are classed by its rows over the
/// seed, a row at a place at least as narrow overriding it; a permission ask (a command, or a tool and what it names) by the one ruler, its rules. Unreadable gives every
/// act and ask `owner`, said once; an unknown class reads owner. A rule's uses are counted in memory and written by the first use a minute or more past the record's
/// last write (any write carries them): a use never rewrites the file each time, never waits, and a restart loses at most that minute's uses.</summary>
sealed class Policy
{
    public const string PolicyChange = "policy.change";
    const string Record = "risk", Writing = "risk-write";
    internal const string Clear = "clear";   // a console row of this class removes the row at its kind, place and paths
    internal const string Allow = "allow", Owner = "owner", Reviewed = "role:", Seeded = "seed";
    internal const string Always = "always-";   // the verb of the owner's "always" at a scope, a role's after a colon: `always-machine`, `always-room:supervisor`
    static readonly TimeSpan UsesWithin = TimeSpan.FromMinutes(1);

    /// <summary>The closed list of the kinds of Daoris's own acts, compared exactly; a kind outside it is the owner's. A later slice adds its own here.</summary>
    static readonly HashSet<string> Kinds = new(StringComparer.Ordinal)
    {
        "work.done", "work.accept", "task.approve", "work.recover", "line.land", "release.start", "publish.outside",
        "spend.money", "direction.set", "check.narrow", "agent.version", "command.change", "quest.publish", PolicyChange,
    };

    /// <summary>The rows a home starts with, one list written out with the record's first write and the owner's to change or delete like any: publishing a quest for another
    /// repository is the `supervisor`'s role (agents review agents), and landing a change to the declaration's own files (`daoris.json`, `daoris.lock`) is the owner's, so a
    /// branch cannot loosen the declaration the next landing runs on.</summary>
    static readonly IReadOnlyList<RiskRow> Starting = [new("quest.publish", "machine", "role", "supervisor"), new("line.land", "machine", "owner", null, ["daoris.json", "daoris.lock"])];

    /// <summary>The kinds whose acts name the paths they change, so a row of theirs may carry paths.</summary>
    internal static readonly IReadOnlyList<string> Pathed = ["line.land"];

    static IReadOnlyList<RiskRow> RowsOf(RiskFile file) => file.Rows ?? Starting;

    /// <summary>The rules a home starts with, as argv prefix rules: the file tools on places inside the copy (a search only where it names its place there), and no
    /// shell. A seed is an allow nobody chose, so ask mode starts from the files of the copy and grows by the owner's answers. Rules of the same list, editable as
    /// any: the record's first write writes them out. No seed is the owner's: what no rule matches is theirs.</summary>
    static readonly IReadOnlyList<AskRule> Seeds = [.. new[]
    {
        "Edit {repo}/**", "Write {repo}/**", "MultiEdit {repo}/**", "NotebookEdit {repo}/**", "Read {repo}/**", "Grep {repo}/**", "Glob {repo}/**",
    }.Select(p => new AskRule(CastRoles.Builder, "machine", p, Allow, default, Seeded))];

    readonly string folder;
    readonly FileStore home;
    readonly FactLog<RiskFact> journal;
    readonly FactLog<PolicyFact> proposals;
    readonly object gate = new();
    readonly IClock clock;
    readonly Dictionary<(string, string, string), (int Uses, DateTimeOffset Last)> uses = [];
    DateTimeOffset written = DateTimeOffset.MinValue;
    bool unreadableSaid;
    readonly Dictionary<(string, string, string), (Class, string?)> judged = [];   // the last verdict recorded for each act (kind, place, actor)
    volatile Memory? memory;
    int writes;

    /// <summary>The record as last read, with the file's stamp then (its time and length, or whether a spare stands where it is missing) and how many writes of
    /// this policy came before the read.</summary>
    sealed record Memory((DateTime, long, bool) Stamp, int Writes, RiskFile File, bool Readable);

    public Policy(string folder, IClock clock)
    {
        this.folder = folder;
        this.clock = clock;
        home = new FileStore(folder);
        journal = new FactLog<RiskFact>(folder, "risk", clock);
        proposals = new FactLog<PolicyFact>(folder, "policy", clock);
        unreadableSaid = journal.Fold(false, (said, f) => f.Type switch { "risk.unreadable" => true, "risk.restored" => false, _ => said });
    }

    static readonly Verdict Unreadable = new(Class.Owner, null, "unreadable", "the risk record cannot be read, so every act is the owner's");

    public Verdict Judge(Act act)
    {
        if (act.Kind == PolicyChange) return Hold(act.Kind, act.Place, act.Actor, new Verdict(Class.Owner, null, "fixed", "changing the policy is always the owner's"), 0);
        if (Readable() is not { } file) return Hold(act.Kind, act.Place, act.Actor, Unreadable, 0);
        if (!Kinds.Contains(act.Kind))
            return Hold(act.Kind, act.Place, act.Actor, new Verdict(Class.Owner, null, "unknown-kind", $"'{act.Kind}' is not a kind the policy knows, so the owner's"), file.Revision);

        // The narrowest place wins; at one place an exact kind beats `*`; at equal precision the stricter class wins, and at equal strictness the record's row.
        var row = Effective(RowsOf(file), act.Kind, act.Place, act.Paths);
        if (row is null) return new Verdict(Class.None, null, "default", $"nothing restricts {act.Kind} here (revision {file.Revision})");
        var rule = $"{row.Place} {row.Kind}";
        var verdict = (Rank(row) switch
        {
            0 => new Verdict(Class.None, null, rule, $"passes at {row.Place} (revision {file.Revision})"),
            1 => new Verdict(Class.Role, row.Role, rule, $"{row.Role} answers (revision {file.Revision})"),
            _ => new Verdict(Class.Owner, null, rule, $"the owner's (revision {file.Revision})"),
        }) with { Paths = row.Paths is { Count: > 0 } };
        return Hold(act.Kind, act.Place, act.Actor, verdict, file.Revision);
    }

    /// <summary>The one ruler for permission asks: of the rules for the asking role at its place or above whose pattern matches the ask, the strictest answer wins (the
    /// owner, then a role, then allow, as Claude Code's ask beats its allow). Every simple command of a compound must be matched; the strictest part decides the
    /// whole; a part no rule matches, or an ask that could not be lowered, is the owner's. A use is counted; a hold is recorded as any is.</summary>
    public Verdict Permit(PermissionAct ask)
    {
        if (Readable() is not { } file) return Hold(PermissionAct.Kind, ask.Place, ask.Actor, Unreadable, 0);
        var mine = RulesOf(file).Where(r => r.Role == ask.Role && Under(ask.Place, r.Place)).ToList();
        var ruled = ask.Parts.Select(part => mine.Where(r => part(r.Pattern)).MaxBy(r => Strictness(r.Answer))).ToList();   // each part's strictest rule
        if (ruled.Count == 0 || ruled.Any(r => r is null))
            return Hold(PermissionAct.Kind, ask.Place, ask.Actor, new Verdict(Class.Owner, null, "no rule", "no rule matches all of it, so the owner answers"), file.Revision);
        foreach (var used in ruled) Used(used!);
        var rule = ruled.MaxBy(r => Strictness(r!.Answer))!;   // the strictest part decides the whole
        var at = $"{rule.Place} {rule.Pattern}";
        return rule.Answer == Allow ? new Verdict(Class.None, null, at, "a rule allows it") : Hold(PermissionAct.Kind, ask.Place, ask.Actor, rule.Answer == Owner
            ? new Verdict(Class.Owner, null, at, "a rule puts it to the owner") : new Verdict(Class.Role, rule.Answer[Reviewed.Length..], at, "a rule puts it to a role"), file.Revision);
    }

    /// <summary>The record where it can be read, saying once when it cannot and once when it can again.</summary>
    RiskFile? Readable()
    {
        var (file, readable) = Load();
        if (!readable) { if (!unreadableSaid) { journal.Append(new RiskFact("risk.unreadable")); unreadableSaid = true; } return null; }
        if (unreadableSaid) { journal.Append(new RiskFact("risk.restored", Revision: file.Revision)); unreadableSaid = false; }
        return file;
    }

    static int Strictness(string answer) => answer == Owner ? 2 : answer == Allow ? 0 : 1;

    static IReadOnlyList<AskRule> RulesOf(RiskFile file) => file.Rules ?? Seeds;

    /// <summary>The row that decides `kind` at `place`, or none: the one rule of the walk above, which the Settings page reads too. A row with paths applies only where one of the
    /// act's `paths` matches one (a glob that overruns its time applies where its row holds, never where it passes), and with no `paths` given every row applies. The narrowest place wins, then an exact
    /// kind over `*`, then a row whose paths matched over one without, then the stricter class.</summary>
    internal static RiskRow? Effective(IEnumerable<RiskRow> rows, string kind, string place, IReadOnlyList<string>? paths = null) =>
        rows.Where(r => Covers(r, kind, place) && (paths is null || r.Paths is not { Count: > 0 } globs || paths.Any(path => globs.Any(g => Fits(g, path, r)))))
            .OrderByDescending(r => (Depth(r.Place), r.Kind == kind, r.Paths is { Count: > 0 }, Rank(r))).FirstOrDefault();

    static bool Fits(string glob, string path, RiskRow row)
    {
        try { return Globs.Match(glob, path, true); }
        catch (RegexMatchTimeoutException) { return Rank(row) > 0; }   // what cannot be read applies only where its row holds, never where it passes
    }

    /// <summary>The record with the owner's picks laid over it: each pick replaces the row at its kind and place (a null row clears it).</summary>
    internal static IReadOnlyList<RiskRow> Apply(IEnumerable<RiskRow> record, IEnumerable<RiskPick> picks)
    {
        var list = picks.ToList();
        return [.. record.Where(r => !list.Any(p => p.Is(r.Kind, r.Place, r.Paths))), .. list.Where(p => p.Row is not null).Select(p => p.Row!)];
    }

    /// <summary>What <paramref name="rows"/> change over the record, by kind, place and paths.</summary>
    internal static IReadOnlyList<RiskPick> Diff(IReadOnlyList<RiskRow> record, IReadOnlyList<RiskRow> rows) =>
    [
        .. record.Concat(rows).Select(r => (r.Kind, r.Place, Paths: r.Paths is { Count: > 0 } ? r.Paths : null)).DistinctBy(k => (k.Kind, k.Place, string.Join('\n', k.Paths ?? [])))
            .OrderBy(k => k.Kind, StringComparer.Ordinal).ThenBy(k => k.Place, StringComparer.Ordinal).ThenBy(k => string.Join('\n', k.Paths ?? []), StringComparer.Ordinal)
            .Select(k => new RiskPick(k.Kind, k.Place, rows.FirstOrDefault(r => new RiskPick(k.Kind, k.Place, null, k.Paths).Is(r.Kind, r.Place, r.Paths)), k.Paths))
            .Where(p => p.Row != record.FirstOrDefault(r => p.Is(r.Kind, r.Place, r.Paths))),
    ];

    /// <summary>Tells each time a verb changed the proposals or the record (a proposal, a decline, an accept, a rule made, changed or removed, the uses written), so the
    /// rows that show them are read again.</summary>
    internal event Action? Changed;

    /// <summary>The acts the owner may set, in order (the policy change is fixed).</summary>
    internal static IReadOnlyList<string> Settable => [.. Kinds.Where(k => k != PolicyChange).OrderBy(k => k, StringComparer.Ordinal)];

    /// <summary>The record as the file holds it, its rules with the uses counted since it was written, and whether it can be read.</summary>
    internal (int Revision, IReadOnlyList<RiskRow> Rows, IReadOnlyList<AskRule> Rules, bool Readable) Standing()
    {
        var (file, readable) = Load();
        return (file.Revision, RowsOf(file), Counted(RulesOf(file)), readable);
    }

    /// <summary>Where an owner's "always" may hold for an ask at a place: its repository (below the machine), its room (the workspace above it, where it has one), everywhere.</summary>
    internal static IReadOnlyList<(string Scope, string Place)> Scopes(string place) =>
        [.. new[] { ("repository", place, 1), ("room", string.Join('/', place.Split('/').Take(2)), 2) }.Where(s => Depth(place) > s.Item3).Select(s => (s.Item1, s.Item2)), ("machine", "machine")];

    /// <summary>A pattern broader than any the card suggests: a bare `*`, or one straight after a command, with no subcommand.</summary>
    internal static bool Broad(string pattern) => pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries) is ["*", ..] or [_, "*", ..];

    /// <summary>A pattern a rule may keep: some tokens.</summary>
    internal static string Checked(string pattern) => pattern.Trim() is { Length: > 0 } kept ? kept : throw WorkWords.Refuse("a rule needs a pattern", WorkWords.RefusedField);

    static (string, string, string) Key(AskRule rule) => (rule.Role, rule.Place, rule.Pattern);

    /// <summary>The owner's acts on the rules: their "always" makes one (the same pattern at the same role and place made again is made afresh), their edit in Settings
    /// changes one, their held *Remove* takes one away with its uses; `by` is whose act. A change is made of the record's own copy of the rule (`old` names it), so its
    /// uses are counted once. The first change writes the seeds out with it.</summary>
    internal async Task RuleAsync(AskRule? old, Func<AskRule?, AskRule?> make, string by, CancellationToken ct)
    {
        using (await home.LockAsync(Writing, TimeSpan.FromSeconds(30), ct))
        {
            if (Load() is not (var file, true)) throw WorkWords.Refuse("the risk record cannot be read", WorkWords.Unreadable);
            var stored = old is null ? null : RulesOf(file).FirstOrDefault(r => Key(r) == Key(old)) ?? throw WorkWords.Refuse("the rule is gone", WorkWords.RefusedRow);
            var made = make(stored);
            Store(file with { Rules = [.. RulesOf(file).Where(r => (old is null || Key(r) != Key(old)) && (made is null || Key(r) != Key(made))), .. made is null ? [] : new[] { made }] });
            var said = made ?? old!;
            var type = made is null ? "rule.removed" : old is null ? "rule.made" : "rule.changed";
            journal.Append(new RiskFact(type, PermissionAct.Kind, said.Place, Rule: $"{said.Role} {said.Pattern} {said.Answer}", By: by));
        }
        Changed?.Invoke();
    }

    /// <summary>A use of a rule, counted in memory; the first a minute or more past the record's last write writes them all, and only that write tells Settings. It
    /// never waits: where the record's lock is held elsewhere, the count waits for the next write.</summary>
    void Used(AskRule rule)
    {
        bool due;
        lock (uses) (uses[Key(rule)], due) = ((uses.GetValueOrDefault(Key(rule)).Uses + 1, clock.Now), clock.Now - written >= UsesWithin);
        if (!due) return;
        try { using var _ = home.Lock(Writing, TimeSpan.Zero); if (Load() is (var file, true)) Store(file); else return; }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { return; }
        Changed?.Invoke();
    }

    /// <summary>The rules with the uses counted since the record was last written.</summary>
    IReadOnlyList<AskRule> Counted(IReadOnlyList<AskRule> rules)
    {
        lock (uses) return [.. rules.Select(r => uses.TryGetValue(Key(r), out var u) ? r with { Uses = r.Uses + u.Uses, Used = u.Last } : r)];
    }

    /// <summary>The one write of the record, under its writing lock, carrying its rules (the seeds, where none were written) and the uses counted since the last; what
    /// memory holds is read again after it.</summary>
    void Store(RiskFile file)
    {
        lock (uses)
            try { home.Write(Record, file with { Rows = RowsOf(file), Rules = Counted(RulesOf(file)) }); uses.Clear(); written = clock.Now; }
            finally { Interlocked.Increment(ref writes); }
    }

    static int Rank(RiskRow row) => row.Class switch { "none" => 0, "role" => 1, _ => 2 };

    /// <summary>A row is well formed when it names a known kind (or `*`), a place and a class of none, role or owner; role names its role.</summary>
    static bool Valid(RiskRow? row) =>
        row is { Kind: { } kind, Place: { } place, Class: { } cls }
        && (kind == "*" || Kinds.Contains(kind)) && !string.IsNullOrWhiteSpace(place)
        && (cls is "none" or "owner" || cls == "role" && !string.IsNullOrWhiteSpace(row.Role)) && (row.Paths ?? []).All(g => !string.IsNullOrWhiteSpace(g));

    /// <summary>A row's paths as the ruler's globs read them: forward-slashed, with no leading `./`, none where none remain.</summary>
    internal static IReadOnlyList<string>? Clean(IEnumerable<string>? paths)
    {
        var kept = (paths ?? []).Select(g => g.Trim().Replace('\\', '/')).Select(g => { while (g.StartsWith("./", StringComparison.Ordinal)) g = g[2..]; return g; }).Where(g => g.Length > 0).Distinct().ToList();
        return kept.Count == 0 ? null : kept;
    }

    static string Digest(IReadOnlyList<RiskRow> rows) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(rows, new JsonSerializerOptions(JsonSerializerDefaults.Web))))).ToLowerInvariant();

    /// <summary>Proposes rows, each laid over the record as a pick that replaces its own row (the same kind, place and paths) and leaves every other as it is, or clears it where its class is `clear` (the console's word for it); what they change
    /// over the record is the proposal's picks. A console's proposal and the window's are the same fact.</summary>
    public Proposal Propose(IReadOnlyList<RiskRow> rows)
    {
        rows = [.. rows.Select(r => r is null ? r! : r with { Paths = Clean(r.Paths) })];
        foreach (var row in rows)
        {
            if (row?.Kind == PolicyChange) throw WorkWords.Refuse("policy.change is fixed", WorkWords.RefusedFixed);
            if (!Valid(row?.Class == Clear ? row with { Class = "none" } : row)) throw WorkWords.Refuse("a row names a known kind, a place and a class", WorkWords.RefusedRow);
            if (row!.Paths is not null && !Pathed.Contains(row.Kind)) throw WorkWords.Refuse("only a landing's row names files", WorkWords.RefusedPaths);
        }
        Proposal proposal;
        lock (gate) proposal = Write(Apply(RowsOf(Load().File), rows.Select(r => new RiskPick(r.Kind, r.Place, r.Class == Clear ? null : r, r.Paths))));
        Changed?.Invoke();
        return proposal;
    }

    Proposal Write(IReadOnlyList<RiskRow> rows)
    {
        var (file, _) = Load();
        var proposal = new Proposal("p-" + Guid.NewGuid().ToString("N")[..8], Digest(rows), rows);
        proposals.Append(new PolicyFact("proposed", proposal.Id, proposal.Digest, rows, file.Revision, Diff(RowsOf(file), rows)));
        return proposal;
    }

    /// <summary>The newest proposal no fact has closed, as the window shows it. One made on a revision the record has left is made again over the record as it stands, with
    /// the same picks (so it never puts back what changed since); where the record already holds them it is withdrawn and none stands. None while the record cannot be read.</summary>
    internal OpenProposal? Open()
    {
        lock (gate)
        {
            var (file, readable) = Load();
            if (!readable) return null;
            var entries = proposals.Read();
            var closed = entries.Where(e => e.Fact.Type is "declined" or "withdrawn" or "accepted").Select(e => e.Fact.Id).ToHashSet();
            if (entries.LastOrDefault(e => e.Fact.Type == "proposed" && !closed.Contains(e.Fact.Id)) is not { Fact: { } open } latest) return null;
            var picks = open.Picks ?? [];
            if (open.BaseRevision == file.Revision) return new(new Proposal(open.Id, open.Digest, open.Rows ?? []), latest.At, picks);
            var rows = Apply(RowsOf(file), picks);
            proposals.Append(new PolicyFact("withdrawn", open.Id));
            if (Diff(RowsOf(file), rows).Count == 0) return null;
            var made = Write(rows);
            var again = proposals.Read().Last(e => e.Fact.Id == made.Id);
            return new(made, again.At, again.Fact.Picks ?? []);
        }
    }

    /// <summary>The owner drops a proposal: it stands no longer.</summary>
    internal void Decline(string id)
    {
        lock (gate) proposals.Append(new PolicyFact("declined", id));
        Changed?.Invoke();
    }

    /// <summary>The window's own change of its standing proposal: this one stands in place of the one it replaces (or none, where the picks leave the record as it is).</summary>
    internal void Replace(string? old, IReadOnlyList<RiskRow>? rows)
    {
        lock (gate)
        {
            if (old is not null) proposals.Append(new PolicyFact("withdrawn", old));
            if (rows is not null) Write(rows);
        }
        Changed?.Invoke();
    }

    /// <summary>The owner's channel, the proposal's id and its digest, on the revision the proposal was made on.</summary>
    public async Task AcceptAsync(string id, string digest, Actor by, CancellationToken ct)
    {
        if (by.Kind != ActorKind.Owner) throw WorkWords.Refuse("only the owner's own channel changes the policy", WorkWords.RefusedChannel);
        using var _ = await home.LockAsync(Writing, TimeSpan.FromSeconds(30), ct);
        var proposal = proposals.Read().Select(e => e.Fact).FirstOrDefault(f => f.Type == "proposed" && f.Id == id)
            ?? throw WorkWords.Refuse($"no proposal {id}", WorkWords.RefusedProposal);
        if (!string.Equals(Digest(proposal.Rows ?? []), digest, StringComparison.OrdinalIgnoreCase)) throw WorkWords.Refuse("the digest does not match", WorkWords.RefusedDigest);
        var file = Load().File;
        if (file.Revision != proposal.BaseRevision) throw WorkWords.Refuse("the policy moved since this was proposed", WorkWords.RefusedStale);
        Store(file with { Revision = file.Revision + 1, Rows = proposal.Rows });
        journal.Append(new RiskFact("policy.changed", Revision: file.Revision + 1, Proposal: id, Digest: proposal.Digest, By: by.Id));
        proposals.Append(new PolicyFact("accepted", id));
        Changed?.Invoke();
    }

    /// <summary>A hold (role or owner) is recorded with its rule and revision unless the last one recorded for the same act had the same class and rule (kept in memory: a restart records one repeat); a pass is not.</summary>
    Verdict Hold(string kind, string place, string actor, Verdict verdict, int revision)
    {
        lock (judged) if (verdict.Class != Class.None && judged.GetValueOrDefault((kind, place, actor)) != (verdict.Class, verdict.Rule))
        {
            judged[(kind, place, actor)] = (verdict.Class, verdict.Rule);
            journal.Append(new RiskFact("risk.judged", kind, place, actor, verdict.Class.ToString().ToLowerInvariant(), verdict.Rule, revision));
        }
        return verdict;
    }

    /// <summary>The record, from memory while the file is as it was read and this policy wrote nothing since, so an ask reads no file; a change, a hand's among
    /// them, is read at once.</summary>
    (RiskFile File, bool Readable) Load()
    {
        var path = Path.Combine(folder, Record + ".json");
        var (before, info) = (Volatile.Read(ref writes), new FileInfo(path));
        var stamp = info.Exists ? (info.LastWriteTimeUtc, info.Length, true) : (default(DateTime), 0L, File.Exists(path + ".spare"));
        if (memory is { } held && held.Stamp == stamp && held.Writes == before) return (held.File, held.Readable);
        var read = Read(path);
        memory = new(stamp, before, read.File, read.Readable);
        return read;
    }

    static (RiskFile File, bool Readable) Read(string path)
    {
        // The main file alone: the store's spare is an older record and never stands in for it.
        var empty = new RiskFile(0, null);
        if (!File.Exists(path)) return (empty, !File.Exists(path + ".spare"));
        try
        {
            var file = JsonSerializer.Deserialize<RiskFile>(FileStore.Text(path), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return file is not null && (file.Rows ?? []).All(Valid) && (file.Rules ?? []).All(r => r is { Role.Length: > 0, Place.Length: > 0, Pattern.Length: > 0, Answer: { } answer, By.Length: > 0 }
                && (answer is Allow or Owner || answer.StartsWith(Reviewed, StringComparison.Ordinal) && answer.Length > Reviewed.Length)) ? (file, true) : (empty, false);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return (empty, false); }
    }

    static bool Covers(RiskRow row, string kind, string place) => (row.Kind == kind || row.Kind == "*") && Under(place, row.Place);

    static bool Under(string place, string at) => place == at || place.StartsWith(at + "/", StringComparison.Ordinal);

    static int Depth(string place) => place.Split('/').Length;
}
