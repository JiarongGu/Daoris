using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Kernel;

namespace Daoris.Access;

/// <summary>The policy: its statements (none written: the starting statements) and the revision of its last change.</summary>
sealed record PolicyFile(int Revision, IReadOnlyList<Statement>? Statements);
/// <summary>The log of the policy (`statements.jsonl`): `statement.made`, `statement.changed` and `statement.removed` with who wrote it and the old and the new statement (what tidying and
/// Undo read), and `policy.unreadable` and `policy.restored`.</summary>
sealed record PolicyFact(string Type, Statement? Old = null, Statement? New = null, string? By = null, int Revision = 0);

/// <summary>The policy decision point (D394, XACML's PDP, Cedar's authorizer), IAM's shape: statements of a principal, an action, a resource, paths and an effect; one evaluation, whose
/// combining algorithm is strictest-wins (Cedar's forbid-overrides and XACML's deny-overrides, with three effects: the strictest matching statement decides, the owner where none
/// does); and the policy administration point, one write path (root's presses write at once, each a fact, the root channel checked on each write). The policy is `policy.json` in the
/// home, held in memory while the file is as it was read. Unreadable gives every act and ask the owner, said once. A harness statement's uses are counted in memory and written by the
/// first use a minute or more past the last write (any write carries them): a use never rewrites the file each time, never waits, and a restart loses at most that minute's uses.
/// It knows no question, row or words of another unit: its callers (the enforcement points) ask, and say a refusal in their own words.</summary>
public sealed class Pdp
{
    const string Record = "policy", Writing = "policy-write", Star = "*", All = Request.DaorisPrefix + "*";
    public const string Seeded = "seed";
    static readonly TimeSpan UsesWithin = TimeSpan.FromMinutes(1);

    /// <summary>The closed list of the Daoris acts, compared exactly; an act outside it is the owner's, before any statement. A later slice adds its own here.</summary>
    static readonly string[] Kinds =
    [
        "work.done", "work.accept", "task.approve", "work.recover", "line.land", "release.start", "publish.outside",
        "spend.money", "direction.set", "check.narrow", "command.change", "quest.publish",
    ];

    /// <summary>The Daoris acts, in order.</summary>
    public static IReadOnlyList<string> Actions { get; } = [.. Kinds.Order(StringComparer.Ordinal)];

    /// <summary>The acts whose requests name the paths they change, so a statement of theirs may carry paths.</summary>
    public static IReadOnlyList<string> Pathed { get; } = ["line.land"];

    static Statement Seed(string principal, string action, string resource, Effect effect, string? reviewer = null, string[]? paths = null) => new(principal, action, resource, paths, effect, reviewer, default, Seeded);

    /// <summary>The statements a home starts with, written out with the policy's first write and root's to change or delete like any: a Daoris act passes; publishing a quest for another repository
    /// is the `supervisor`'s to review (agents review agents); landing a change to the declaration's own files is the owner's, so a branch cannot loosen the declaration the next landing runs
    /// on; and the builder's file tools on places inside its copy (a search only where it names its place there) and its own served tools (Daoris's own, which their handlers govern), and no
    /// shell. A starting allow is one nobody chose, so ask mode starts from the files of the copy and grows by the owner's answers.</summary>
    static readonly IReadOnlyList<Statement> Starting =
    [
        Seed(Star, All, "machine", Effect.Allow),
        Seed(Star, Request.DaorisPrefix + "quest.publish", "machine", Effect.Review, "supervisor"),
        Seed(Star, Request.DaorisPrefix + "line.land", "machine", Effect.Owner, paths: ["daoris.json", "daoris.lock"]),
        .. new[]
        {
            "Edit {repo}/**", "Write {repo}/**", "MultiEdit {repo}/**", "NotebookEdit {repo}/**", "Read {repo}/**", "Grep {repo}/**", "Glob {repo}/**", "mcp__daoris__ask *", "mcp__daoris__quest *", "mcp__daoris__say *", "mcp__daoris__git_status *", "mcp__daoris__git_diff *", "mcp__daoris__git_log *", "mcp__daoris__run_check *", "mcp__daoris__commit *", "mcp__daoris__run_script *",
        }.Select(p => Seed(CastRoles.Builder, p, "machine", Effect.Allow)),
    ];

    static IReadOnlyList<Statement> StatementsOf(PolicyFile file) => file.Statements ?? Starting;

    readonly string folder;
    readonly FileStore home;
    readonly FactLog<PolicyFact> journal;
    readonly IClock clock;
    readonly Dictionary<string, (int Uses, DateTimeOffset Last)> uses = [];
    DateTimeOffset written = DateTimeOffset.MinValue;
    bool unreadableSaid;
    volatile Memory? memory;
    int writes;

    /// <summary>The policy as last read, with the file's stamp then (its time and length, or whether a spare stands where it is missing) and how many writes of
    /// this policy came before the read.</summary>
    sealed record Memory((DateTime, long, bool) Stamp, int Writes, PolicyFile File, bool Readable);

    public Pdp(string folder, IClock clock)
    {
        this.folder = folder;
        this.clock = clock;
        home = new FileStore(folder);
        journal = new FactLog<PolicyFact>(folder, "statements", clock);
        unreadableSaid = journal.Fold(false, (said, f) => f.Type switch { "policy.unreadable" => true, "policy.restored" => false, _ => said });
    }

    static bool IsDaoris(string action) => action.StartsWith(Request.DaorisPrefix, StringComparison.Ordinal);

    static Decision Decided(Statement? statement) => statement is null ? new(Effect.Owner, null, null, Decision.Unmatched)
        : new(statement.Effect, statement.Effect == Effect.Review ? statement.Reviewer : null, statement, Decision.Matched);

    /// <summary>The one evaluation: of the statements whose principal, action, resource and paths match the request, the strictest effect wins (owner, then review, then allow), the
    /// owner where none does, for an act the closed list does not name (before any statement) and where the policy cannot be read. A Daoris act meets only `daoris:` statements and a
    /// harness ask only the others. Every simple command of a compound must be matched; the strictest part decides the whole. A pattern or glob that overruns its time matches only a
    /// statement stricter than allow. A harness statement's use is counted.</summary>
    public Decision Evaluate(Request request)
    {
        var daoris = IsDaoris(request.Action);
        if (daoris && !Kinds.Contains(request.Action[Request.DaorisPrefix.Length..])) return new(Effect.Owner, null, null, Decision.Unknown);
        if (Readable() is not { } file) return new(Effect.Owner, null, null, Decision.Unreadable);
        var here = StatementsOf(file).Where(s => IsDaoris(s.Action) == daoris && (s.Principal == Star || s.Principal == request.Principal) && Under(request.Resource, s.Resource)).ToList();
        if (daoris) return Decided(here.Where(s => s.Action is All || s.Action == request.Action).Where(s => Fits(s, request.Paths)).MaxBy(s => s.Effect));
        var ruled = (request.Parts ?? []).Select(part => here.Where(s => Matches(part, s)).MaxBy(s => s.Effect)).ToList();   // each part's strictest statement
        if (ruled.Count == 0 || ruled.Any(r => r is null)) return Decided(null);
        foreach (var used in ruled) Used(used!);
        return Decided(ruled.MaxBy(r => r!.Effect));
    }

    static bool Matches(Func<string, bool> part, Statement statement)
    {
        try { return part(statement.Action); }
        catch (RegexMatchTimeoutException) { return statement.Effect > Effect.Allow; }   // what cannot be read applies only where its statement holds, never where it passes
    }

    static bool Fits(Statement statement, IReadOnlyList<string>? paths)
    {
        if (statement.Paths is not { Count: > 0 } globs) return true;
        return (paths ?? []).Any(path => globs.Any(glob =>
        {
            try { return Globs.Match(glob, path, true); }
            catch (RegexMatchTimeoutException) { return statement.Effect > Effect.Allow; }
        }));
    }

    /// <summary>The policy where it can be read, saying once when it cannot and once when it can again.</summary>
    PolicyFile? Readable()
    {
        var (file, readable) = Load();
        if (!readable) { if (!unreadableSaid) { journal.Append(new PolicyFact("policy.unreadable")); unreadableSaid = true; } return null; }
        if (unreadableSaid) { journal.Append(new PolicyFact("policy.restored", Revision: file.Revision)); unreadableSaid = false; }
        return file;
    }

    /// <summary>Tells each time a write changed the policy (a statement made, changed or removed, the uses written), so the rows that show it are read again.</summary>
    public event Action? Changed;

    /// <summary>The policy as the file holds it, its statements with the uses counted since it was written, and whether it can be read.</summary>
    public (int Revision, IReadOnlyList<Statement> Statements, bool Readable) Standing()
    {
        var (file, readable) = Load();
        return (file.Revision, Counted(StatementsOf(file)), readable);
    }

    /// <summary>A statement's identity: its principal, action, resource and paths. Writing the same key again replaces the statement.</summary>
    public static string Key(Statement s) => string.Join('\n', [s.Principal, s.Action, s.Resource, .. s.Paths ?? []]);

    /// <summary>A statement's paths as the ruler's globs read them: forward-slashed, with no leading `./`, none where none remain.</summary>
    public static IReadOnlyList<string>? Clean(IEnumerable<string>? paths)
    {
        var kept = (paths ?? []).Select(g => g.Trim().Replace('\\', '/')).Select(g => { while (g.StartsWith("./", StringComparison.Ordinal)) g = g[2..]; return g; }).Where(g => g.Length > 0).Distinct().ToList();
        return kept.Count == 0 ? null : kept;
    }

    /// <summary>Whether a statement is well formed as the file holds it: a principal, an action (a Daoris one the closed list names, or `daoris:*`), a place, a defined effect
    /// (a review names its reviewer), and who made it.</summary>
    static bool Valid(Statement? s) =>
        s is { Principal.Length: > 0, Action.Length: > 0, Resource.Length: > 0, By.Length: > 0 }
        && Enum.IsDefined(s.Effect) && (s.Effect != Effect.Review || !string.IsNullOrWhiteSpace(s.Reviewer)) && (s.Paths ?? []).All(g => !string.IsNullOrWhiteSpace(g))
        && (!IsDaoris(s.Action) || s.Action == All || Kinds.Contains(s.Action[Request.DaorisPrefix.Length..]));

    /// <summary>What root may write: a valid statement in its clean form. A Daoris act's statement is for principal `*` alone in this slice, and only a landing's names files.</summary>
    static Statement Admitted(Statement s)
    {
        var made = s with { Action = s.Action.Trim(), Principal = s.Principal.Trim(), Resource = s.Resource.Trim(), Paths = Clean(s.Paths), Reviewer = s.Effect == Effect.Review ? s.Reviewer?.Trim() : null };
        if (made.Action.Length == 0) throw new AccessRefusedException(Refusal.Field, "a statement needs an action");
        if (!Valid(made with { By = "-" }) || IsDaoris(made.Action) && made.Principal != Star) throw new AccessRefusedException(Refusal.Row, "a statement names a known action, a place and an effect");
        if (made.Paths is not null && made.Action != Request.DaorisPrefix + Pathed[0]) throw new AccessRefusedException(Refusal.Paths, "only a landing's statement names files");
        return made;
    }

    /// <summary>Root's write, at once: the statement replaces the one of its key, made now by `by`, its uses afresh.</summary>
    public Task SetAsync(Statement statement, Actor by, CancellationToken ct) => ChangeAsync(null, _ => statement with { Made = clock.Now, By = by.Id, Used = null, Uses = 0 }, by, ct);

    /// <summary>Root's removal of the statement of that key, with its uses.</summary>
    public Task RemoveAsync(string principal, string action, string resource, IReadOnlyList<string>? paths, Actor by, CancellationToken ct) =>
        ChangeAsync(new Statement(principal, action, resource, Clean(paths), Effect.Owner, null, default, ""), _ => null, by, ct);

    /// <summary>The one write: root's `by` (the channel is checked here, for every write) takes away the statement `old` names and puts `make` of the policy's own copy of it (its uses
    /// counted once; a statement of the same key is replaced). The first change writes the starting statements out with it, and the fact names who and the old and the new statement.</summary>
    public async Task ChangeAsync(Statement? old, Func<Statement?, Statement?> make, Actor by, CancellationToken ct)
    {
        if (by.Kind != ActorKind.Owner) throw new AccessRefusedException(Refusal.Channel, "only the owner's own channel changes the policy");
        using (await home.LockAsync(Writing, TimeSpan.FromSeconds(30), ct))
        {
            if (Load() is not (var file, true)) throw new AccessRefusedException(Refusal.Unreadable, "the policy cannot be read");
            var all = StatementsOf(file);
            var stored = old is null ? null : all.FirstOrDefault(s => Key(s) == Key(old)) ?? throw new AccessRefusedException(Refusal.Gone, "the statement is gone");
            var made = make(stored) is { } wanted ? Admitted(wanted) : null;
            var replaced = stored ?? (made is null ? null : all.FirstOrDefault(s => Key(s) == Key(made)));
            lock (uses) { if (stored is null && made is not null) uses.Remove(Key(made)); else if (made is null) uses.Remove(Key(stored!)); }   // a statement written afresh or removed leaves no counted use behind
            Store(file with { Revision = file.Revision + 1, Statements = [.. all.Where(s => (stored is null || Key(s) != Key(stored)) && (made is null || Key(s) != Key(made))), .. made is null ? [] : new[] { made }] });
            journal.Append(new PolicyFact(made is null ? "statement.removed" : replaced is null ? "statement.made" : "statement.changed", replaced, made, by.Id, file.Revision + 1));
        }
        Changed?.Invoke();
    }

    /// <summary>A use of a statement, counted in memory; the first a minute or more past the last write writes them all, and only that write tells Settings. It never waits:
    /// where the lock is held elsewhere, the count waits for the next write.</summary>
    void Used(Statement statement)
    {
        bool due;
        lock (uses) (uses[Key(statement)], due) = ((uses.GetValueOrDefault(Key(statement)).Uses + 1, clock.Now), clock.Now - written >= UsesWithin);
        if (!due) return;
        try { using var _ = home.Lock(Writing, TimeSpan.Zero); if (Load() is (var file, true)) Store(file); else return; }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { return; }
        Changed?.Invoke();
    }

    /// <summary>The statements with the uses counted since the policy was last written.</summary>
    IReadOnlyList<Statement> Counted(IReadOnlyList<Statement> statements)
    {
        lock (uses) return [.. statements.Select(s => uses.TryGetValue(Key(s), out var u) ? s with { Uses = s.Uses + u.Uses, Used = u.Last } : s)];
    }

    /// <summary>The one write of the policy, under its writing lock, carrying its statements (the starting ones, where none were written) and the uses counted since the last; what
    /// memory holds is read again after it.</summary>
    void Store(PolicyFile file)
    {
        lock (uses)
            try { home.Write(Record, file with { Statements = Counted(StatementsOf(file)) }); uses.Clear(); written = clock.Now; }
            finally { Interlocked.Increment(ref writes); }
    }

    /// <summary>The policy, from memory while the file is as it was read and this policy wrote nothing since, so an ask reads no file; a change, a hand's among
    /// them, is read at once.</summary>
    (PolicyFile File, bool Readable) Load()
    {
        var path = Path.Combine(folder, Record + ".json");
        var (before, info) = (Volatile.Read(ref writes), new FileInfo(path));
        var stamp = info.Exists ? (info.LastWriteTimeUtc, info.Length, true) : (default(DateTime), 0L, File.Exists(path + ".spare"));
        if (memory is { } held && held.Stamp == stamp && held.Writes == before) return (held.File, held.Readable);
        var read = Read(path);
        memory = new(stamp, before, read.File, read.Readable);
        return read;
    }

    static (PolicyFile File, bool Readable) Read(string path)
    {
        // The main file alone: the store's spare is an older policy and never stands in for it.
        var empty = new PolicyFile(0, null);
        if (!File.Exists(path)) return (empty, !File.Exists(path + ".spare"));
        try
        {
            var file = JsonSerializer.Deserialize<PolicyFile>(FileStore.Text(path), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return file is not null && (file.Statements ?? []).All(Valid) ? (file, true) : (empty, false);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return (empty, false); }
    }

    static bool Under(string place, string at) => place == at || place.StartsWith(at + "/", StringComparison.Ordinal);
}
