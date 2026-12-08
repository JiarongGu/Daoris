using System.Text.Json;
using System.Text.RegularExpressions;
using Daoris.Kernel;

namespace Daoris.Access;

/// <summary>The policy: its rules (none written: the starting rules) and the revision of its last change.</summary>
sealed record PolicyFile(int Revision, IReadOnlyList<Rule>? Rules);
/// <summary>One decision as the ledger keeps it: who called (role, actor), the act, the place and paths, what was decided, by which resolver and rule, and why.</summary>
public sealed record Decided(string? Role, string Actor, string Act, string Place, IReadOnlyList<string>? Paths, Effect Effect, string? Resolver, string Reason, string? Rule, string? Subject = null, string? Session = null, DateTimeOffset? Until = null);
/// <summary>The log of the rules (`rules.jsonl`): `rule.made`, `rule.changed` and `rule.removed` with who wrote it, `rule.expired` (a rule whose time or session ended, swept at the next write: no `by`) and the old and the new rule (what tidying and Undo read),
/// and `policy.unreadable` and `policy.restored`; the decisions are `decided` facts in `decided.jsonl`, a log of their own (D396).</summary>
sealed record PolicyFact(string Type, Rule? Old = null, Rule? New = null, string? By = null, int Revision = 0, Decided? Verdict = null);

/// <summary>The gate (D394, D396; XACML's decision point, Cedar's authorizer), IAM's shape: rules of a role, an act, a place, paths and an effect; one evaluation whose combining
/// algorithm is strictest-wins (allow, then an ask of a role, then an ask of root, then deny; root where no rule matches); the ledger, one `decided` fact per decision but a
/// plain allow of a `run`; and the held acts (D397: root holds every one, a role only by a rule; decided as any act is, D401) and the one write path (each write at once, a fact, bounded as D401 says: a tightening by a holder of `grant`, a loosening of a held act only where the writer holds it, of a pattern act by root alone). The policy is `policy.json` in the home, held in
/// memory while the file is as it was read. Unreadable gives every act root, said once. A `run` rule's uses are counted in memory and written by the first use a minute or more past
/// the last write (any write carries them): a use never rewrites the file each time, never waits, and a restart loses at most that minute's uses. It knows no question, row or words of
/// another unit: its callers (the enforcement points) ask, and say a refusal in their own words.</summary>
public sealed class Gate : IPermits
{
    const string Record = "policy", Writing = "policy-write", Star = Act.Any;
    public const string Seeded = "seed", Root = "root";
    static readonly TimeSpan UsesWithin = TimeSpan.FromMinutes(1);

    /// <summary>The closed list of the acts a rule may name besides `run`, `*` and the held acts (`Acts.Held`), compared exactly; an act outside it is root's, before any rule. A later slice adds its own here.</summary>
    static readonly string[] Kinds = [Act.Land, Act.Part];

    /// <summary>The acts root may set, in order.</summary>
    public static IReadOnlyList<string> Actions { get; } = [.. Kinds.Order(StringComparer.Ordinal)];

    static Rule Seed(string role, string act, string place, Effect effect, string? resolver = null, string[]? paths = null, string? pattern = null) => new(role, act, pattern, place, paths, effect, resolver, default, Seeded);

    /// <summary>The rules a home starts with, written out with the policy's first write and root's to change or delete like any: an act passes; a builder publishing a session for another repository
    /// is the `supervisor`'s to review (agents review agents; any other role falls to the allow); landing a change to the declaration's own files or to an agent's project settings (`.claude`, `.codex`, `.mcp.json`) is root's, so a branch cannot loosen what the next landing or session runs
    /// on; and the builder's file tools on places inside its copy (a search only where it names its place there) and its own served tools (Daoris's own, which their handlers govern), and no
    /// shell. A starting allow is one nobody chose, so ask mode starts from the files of the copy and grows by root's answers.</summary>
    static readonly IReadOnlyList<Rule> Starting =
    [
        Seed(Star, Star, "machine", Effect.Allow),
        Seed(CastRoles.Builder, Act.Part, "machine", Effect.Ask, "supervisor"),
        Seed(Star, Act.Land, "machine", Effect.Ask, Root, paths: ["daoris.json", "daoris.lock", "**/.claude/**", "**/.codex/**", ".mcp.json"]),
        .. new[]
        {
            "Edit {repo}/**", "Write {repo}/**", "MultiEdit {repo}/**", "NotebookEdit {repo}/**", "Read {repo}/**", "Grep {repo}/**", "Glob {repo}/**", "mcp__daoris__ask *", "mcp__daoris__ask_part *", "mcp__daoris__say *", "mcp__daoris__git_status *", "mcp__daoris__git_diff *", "mcp__daoris__git_log *", "mcp__daoris__run_check *", "mcp__daoris__commit *", "mcp__daoris__run_script *",
        }.Select(p => Seed(CastRoles.Builder, Act.Run, "machine", Effect.Allow, pattern: p)),
    ];

    static IReadOnlyList<Rule> RulesOf(PolicyFile file) => file.Rules ?? Starting;

    readonly string folder;
    readonly FileStore home;
    readonly FactLog<PolicyFact> journal, ledger;   // the rules' own changes, and the decisions apart from them, which grow with every ask
    readonly HashSet<string> told = [];
    readonly TimeProvider clock;
    readonly Func<string, bool> open;
    readonly IWorkArea places;
    readonly Dictionary<string, (int Uses, DateTimeOffset Last)> uses = [];
    DateTimeOffset written = DateTimeOffset.MinValue;
    bool unreadableSaid;
    volatile Memory? memory;
    int writes;

    /// <summary>The policy as last read, with the file's stamp then (its time and length, or whether a spare stands where it is missing) and how many writes of
    /// this policy came before the read.</summary>
    sealed record Memory((DateTime, long, bool) Stamp, int Writes, PolicyFile File, bool Readable);

    /// <summary>`open` says whether a session is open (Work's reader of its sessions), so a closed session's rules are never in force; a reader that fails says it is not. `places` is the work area a rule's `{repo}/` token is placed in, required: without it every such rule would go to root unsaid.</summary>
    public Gate(string folder, TimeProvider clock, Func<string, bool> open, IWorkArea places)
    {
        this.folder = folder;
        this.clock = clock;
        this.open = open;
        this.places = places;
        home = new FileStore(folder);
        journal = new FactLog<PolicyFact>(folder, "rules", clock);
        ledger = new FactLog<PolicyFact>(folder, "decided", clock);
        unreadableSaid = journal.Fold(false, (said, f) => f.Type switch { "policy.unreadable" => true, "policy.restored" => false, _ => said });
    }

    /// <summary>Whether the actor is root's seat: the principal attribute the decisions read, unrestricted, which no rule binds.</summary>
    static bool Seated(Actor by) => by.Kind == ActorKind.Root;

    /// <summary>Whether the caller holds the act at the place (D397). Root holds every act, here alone, and no rule is read against it. Anyone else holds a held act only where a rule of its role
    /// (or `*`, for an actor that has a role) allows it at a place covering this one and none denies it; an actor with no role, the anonymous one, holds none. A rule of act `*` grants none of them, but a deny of `*` takes them all away.</summary>
    public bool Holds(Actor by, string act, string place = "machine") =>
        Seated(by) || by.Role is { } role && Acts.Held.Contains(act) && Readable() is { } file && Held(role, act, place, Alive(RulesOf(file), by.Session)).Effect == Effect.Allow;

    /// <summary>Whether a rule's end is past: its time has come, or its session is not open (29-lifetimes). The one test of an end: what is decided on, shown and swept all leave out what it names.</summary>
    bool Gone(Rule rule) => rule.Until is { } end && end <= clock.GetUtcNow() || rule.Session is { } session && !Open(session);

    /// <summary>Whether the reader says the session is open; one that cannot say (its ledger fails to read) says no, so its rules match nothing and no other decision is touched.</summary>
    bool Open(string session)
    {
        try { return open(session); }
        catch (Exception) { return false; }
    }

    /// <summary>The rules in force for a session (29-lifetimes): those not gone which are every session's or this one's; `ended` leaves the end out, to read what an act had before a rule ended. Every list the gate decides on is made through it.</summary>
    IReadOnlyList<Rule> Alive(IReadOnlyList<Rule> rules, string? session, bool ended = false) =>
        [.. rules.Where(s => (s.Session is null || s.Session == session) && (ended || !Gone(s)))];   // another session's rule is never asked about

    static DateTimeOffset Ends(Rule rule) => rule.Until ?? DateTimeOffset.MaxValue;

    /// <summary>Whether `made` may take the place of `old`, a rule of its key: a rule that ends replaces only an allow that ends the same way (a session's or a time's), never an always, an ask or a deny, which would lapse with it.</summary>
    static bool Replaces(Rule made, Rule old) => made is { Until: null, Session: null } || old.Effect == Effect.Allow && (made.Until is null) == (old.Until is null);

    /// <summary>A held act, decided as any is: a rule of the role (or `*`) at a place covering this one that denies it denies it (a deny of `*` too), one that allows it allows it, else root is asked.</summary>
    static Decision Held(string? role, string act, string place, IReadOnlyList<Rule> rules)
    {
        var here = rules.Where(s => (s.Act == act || s.Act == Star && s.Effect == Effect.Deny) && (s.Role == Star || s.Role == role) && Under(place, s.Place)).ToList();
        return Decided(here.FirstOrDefault(s => s.Effect == Effect.Deny) ?? (role is null ? null : here.FirstOrDefault(s => s.Effect == Effect.Allow && s.Pattern is null or "*" && s.Paths is null)));   // a caller with no role holds nothing by a rule, as Holds says
    }

    /// <summary>The one bound on a write by anyone but root (D401). Each change a write makes is classed by its own rule's key (role, act, pattern, paths, place), the old rule to the new. A tightening (an added ask
    /// of root or deny, the removal of an allow, a replacement of strictly higher rank) passes for a holder of `grant` at the rule's place with no rule of its own role or `*` stricter than allow for `grant` there or
    /// below. Everything else is a loosening (a lower rank, the same rank put to another resolver, the removal of an ask or a deny, a new allow or ask of a role): of a held act it passes only where the writer holds that
    /// act at the place with no restriction of its own there or below; of a pattern act (`run`, `land`, `ask.part`, `*`) it is root's alone, because whether one pattern lies within another cannot be checked soundly
    /// here. Delegating a pattern act waits for a named need.</summary>
    Refusal? Unbound(Actor by, Rule? old, Rule? made, IReadOnlyList<Rule> rules, bool granted = false)
    {
        var rule = made ?? old!;
        bool Unrestricted(string act, IReadOnlyList<Rule> held) => Seated(by) || Clear(by.Role, act, rule.Place, held);   // the seat's actor by its attribute; a role where it holds the act and no rule of its role or `*` is stricter there or below
        if (!granted && !Unrestricted(Acts.Grant, rules)) return Refusal.Permission;   // what was written stands after its `grant` goes: every rule in force counts
        if (Tightens(old, made)) return null;
        var ends = old is { Effect: not Effect.Allow } ? DateTimeOffset.MaxValue : Ends(rule);   // taking the place of an ask or a deny, or removing one, is endless
        return Unrestricted(rule.Act, [.. rules.Where(s => Ends(s) >= ends)]) ? null : Refusal.Wider;   // a hold hands on only what ends no later than it does
    }

    static bool Tightens(Rule? old, Rule? made) =>
        made is null ? old?.Effect == Effect.Allow
        : old is null ? made.Effect == Effect.Deny || made.Effect == Effect.Ask && made.Resolver == Root
        : Rank(made) > Rank(old) || Rank(made) == Rank(old) && made.Resolver == old.Resolver && Ends(made) <= Ends(old);   // no change loosens nothing; a later or removed end does

    /// <summary>Whether the role holds the act at the place and no rule of its role or `*` is stricter than allow for it there or below.</summary>
    static bool Clear(string? role, string act, string place, IReadOnlyList<Rule> rules) =>
        role is not null && Held(role, act, place, rules).Effect == Effect.Allow
        && !rules.Any(s => (s.Act == act || s.Act == Star && s.Effect == Effect.Deny) && (s.Role == Star || s.Role == role) && Rank(s) > 0 && Under(s.Place, place));

    /// <summary>Why `by` may not write this rule now, as a write would be judged (null: it may); what the answer of a card that writes a rule is held to before it stands.</summary>
    public Refusal? WhyNot(Actor by, Rule rule)
    {
        var rules = Readable() is { } file ? Alive(RulesOf(file), null) : [];
        var old = rules.FirstOrDefault(s => Key(s) == Key(rule));
        var refused = old is not null && !Replaces(rule, old) && old.Effect != Effect.Allow ? Refusal.Row : Unbound(by, old, rule, rules);   // a rule that ends never takes the place of an ask or a deny
        return refused is { } why ? Readable() is null ? Refusal.Unreadable : why : null;
    }

    /// <summary>How strict a rule is: allow, an ask of a role, an ask of root, deny.</summary>
    static int Rank(Rule rule) => Strictness(rule.Effect, rule.Resolver);


    /// <summary>The strictness of an effect: allow 0, an ask of a role 1, an ask of root 2, deny 3.</summary>
    public static int Strictness(Effect effect, string? resolver) => effect switch { Effect.Allow => 0, Effect.Deny => 3, _ => resolver == Root ? 2 : 1 };

    static Decision Decided(Rule? rule) => rule is null ? new(Effect.Ask, Root, null, Decision.Unmatched)
        : new(rule.Effect, rule.Effect == Effect.Ask ? rule.Resolver : null, rule, Decision.Matched);

    /// <summary>The decision, written as a `decided` fact (none for a plain allow of a `run`, by far the commonest, whose matched rules' uses are counted; a command refused or asked counts none). The
    /// subject is what the fact names (an ask's question, which the audit joins). A subject decided `again` (a landing's recheck) is written once for that subject and rule, wherever it is first acted on;
    /// it is marked told only once its fact is written, so a failed write is tried again. Any other is decided once and nothing of it is held, so the gate does not grow with every ask.</summary>
    public Decision Decide(Act act, string? subject = null, bool again = false)
    {
        var used = new List<Rule>();
        var decision = Walk(act, used);
        if (decision.Effect != Effect.Allow) decision = decision with { Ended = EndedOf(act) };
        if (act.Kind == Act.Run && decision.Effect == Effect.Allow) { foreach (var rule in used) Used(rule); return decision; }
        var key = decision.Rule is null ? null : Key(decision.Rule).Replace('\n', ' ');
        var subjectKey = $"{subject}|{key}|{decision.Effect}|{decision.Resolver}";
        var fact = new PolicyFact("decided", Verdict: new(act.Role, act.Actor, act.Kind, act.Place, act.Paths, decision.Effect, decision.Resolver, decision.Reason, key, subject, act.Session, decision.Rule?.Until));
        if (!again) ledger.Append(fact);   // the log locks itself: only a recheck's once-only needs the gate's lock
        else lock (told)
        {
            if (told.Contains(subjectKey)) return decision;   // the same subject under the same rule is the one decision, acted on again
            ledger.Append(fact);
            told.Add(subjectKey);
        }
        Judged?.Invoke();
        return decision;
    }

    /// <summary>A test's seam: how many subjects' decisions are held as told.</summary>
    internal int Told { get { lock (told) return told.Count; } }

    /// <summary>The decision of an act by this caller: the seat's actor is allowed every act, and no rule is read against it; anyone else's is `Decide`'s.</summary>
    public Decision Decide(Actor by, Act act, string? subject = null) => Seated(by) ? new(Effect.Allow, null, null, Decision.Matched) : Decide(act, subject);

    /// <summary>One line of the audit: a decision (its verdict) or a rule made, changed or removed (its rule and who wrote it), with its id (d or r and the log's sequence) and when.</summary>
    public sealed record Audited(string Id, DateTimeOffset At, string Type, Decided? Verdict, Rule? Rule, string? By);

    /// <summary>The newest decisions and rule writes, newest first, and how many there are in all. A plain allowed command is none: its rule counts it.</summary>
    public (IReadOnlyList<Audited> Newest, int Total) Audit(int newest)
    {
        var all = ledger.Read().Select(l => new Audited("d" + l.Seq, l.At, "decided", l.Fact.Verdict, null, null))
            .Concat(journal.Read().Where(l => l.Fact.Type is "rule.made" or "rule.changed" or "rule.removed").Select(l => new Audited("r" + l.Seq, l.At, l.Fact.Type, null, l.Fact.New ?? l.Fact.Old, l.Fact.By)))
            .OrderByDescending(a => a.At).ThenByDescending(a => a.Id.Length).ThenByDescending(a => a.Id, StringComparer.Ordinal).ToList();
        return ([.. all.Take(newest)], all.Count);
    }

    /// <summary>The id a rule's row stands under in Settings: its key, hashed.</summary>
    public static string IdOf(Rule rule) => "rule/" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Key(rule))))[..12].ToLowerInvariant();

    /// <summary>When the allow an act would have had ended, the latest end, where only rules that have ended stand between it and an allow: what a card says of an earlier grant.</summary>
    DateTimeOffset? EndedOf(Act act)
    {
        var used = new List<Rule>();
        var counted = Walk(act, used, null, true);
        return counted.Effect == Effect.Allow ? used.Append(counted.Rule!).Where(s => s.Until is { } end && end <= clock.GetUtcNow()).Max(s => s.Until) : null;
    }

    /// <summary>The decision the act would get with these rules added (one of a key replaces the rule of it), written nowhere: what a card asks before it offers an allow, so none is offered that a stricter rule would leave without effect.</summary>
    public Decision With(Act act, IReadOnlyList<Rule> candidates) => Walk(act, null, candidates);

    /// <summary>The same decision, written nowhere: what Settings reads to say which rule decides, and a question's re-check of the decision its asker made.</summary>
    public Decision Explain(Act act) => Walk(act, null);

    /// <summary>The one evaluation: of the rules whose role, act, place and paths match the act, the strictest wins (deny, then an ask of root, then of a role, then allow), root where
    /// none does, for an act the closed list does not name (before any rule) and where the policy cannot be read. A `run` meets only rules of the act `run`, a Daoris act only the others.
    /// Every simple command of a compound must be matched; the strictest part decides the whole. A pattern or glob that overruns its time matches only a rule stricter than allow. The rules
    /// that matched a `run` are put in <paramref name="used"/>.</summary>
    Decision Walk(Act act, List<Rule>? used, IReadOnlyList<Rule>? extra = null, bool ended = false)
    {
        var run = act.Kind == Act.Run;
        var held = Acts.Held.Contains(act.Kind);
        if (!run && !held && !Kinds.Contains(act.Kind)) return new(Effect.Ask, Root, null, Decision.Unknown);
        var rules = Readable() is { } file ? Alive(RulesOf(file), act.Session, ended) : null;
        if (rules is null) return new(Effect.Ask, Root, null, Decision.Unreadable);
        if (extra is not null) rules = [.. rules.Where(s => extra.All(c => Key(c) != Key(s) || !Replaces(c, s))), .. extra.Where(c => rules.All(s => Key(s) != Key(c) || Replaces(c, s)))];   // a candidate that ends adds beside a rule it may not replace: it is dropped, and that rule decides
        if (held) return Held(act.Role, act.Kind, act.Place, rules);
        var here = rules.Where(s => (s.Act == Act.Run) == run && (s.Role == Star || s.Role == act.Role) && Under(act.Place, s.Place)).ToList();
        if (!run) return Decided(here.Where(s => s.Act == Star || s.Act == act.Kind).Where(s => Fits(s, act.Paths)).MaxBy(Rank));
        var resolved = new Resolution(act.Command, places);   // asked afresh at each evaluation, so a link changed since the ask is seen
        var ruled = (act.Command?.Parts ?? []).Select(part => here.Where(s => Matches(part, s, resolved)).MaxBy(Rank)).ToList();   // each part's strictest rule
        used?.AddRange(ruled.OfType<Rule>());
        if (ruled.FirstOrDefault(r => r?.Effect == Effect.Deny) is { } denied) return Decided(denied);   // a denied part denies the whole, whatever the others match or miss
        if (ruled.Count == 0 || ruled.Any(r => r is null)) return Decided(null);
        return Decided(ruled.MaxBy(r => Rank(r!)));
    }

    static bool Matches(IReadOnlyList<string> part, Rule rule, Resolution resolved)
    {
        try { return Matcher.Matches(rule.Pattern!, part, resolved); }
        catch (RegexMatchTimeoutException) { return Rank(rule) >= 2; }   // what cannot be read applies only where its rule asks root or denies: never where it passes, and never as an ask of a role, which would answer for root
    }

    static bool Fits(Rule rule, IReadOnlyList<string>? paths)
    {
        if (rule.Paths is not { Count: > 0 } globs) return true;
        return (paths ?? []).Any(path => globs.Any(glob =>
        {
            try { return Globs.Match(glob, path, true); }
            catch (RegexMatchTimeoutException) { return Rank(rule) >= 2; }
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

    /// <summary>Tells each time a write changed the policy (a rule made, changed or removed, the uses written), so the rows that show it are read again.</summary>
    public event Action? Changed;

    /// <summary>Told on the deciding thread after a decision was written to the ledger (never for a plain allowed command), so a listener only asks for its rows to be read again and never makes the caller wait. Settings is not told: a use never refreshes it.</summary>
    public event Action? Judged;

    /// <summary>The policy as the file holds it, its rules with the uses counted since it was written, and whether it can be read.</summary>
    public (int Revision, IReadOnlyList<Rule> Rules, bool Readable) Standing()
    {
        var (file, readable) = Load();
        return (file.Revision, readable ? Counted([.. RulesOf(file).Where(s => !Gone(s))]) : [], readable);
    }

    /// <summary>A rule's identity: its role, act, pattern, place, session and paths (its end is no part of it: a second grant of a key replaces the first). Writing the same key again replaces the rule.</summary>
    public static string Key(Rule s) => string.Join('\n', [s.Role, s.Act, s.Pattern ?? "", s.Place, s.Session ?? "", .. s.Paths ?? []]);

    /// <summary>A rule's paths as the gate's globs read them: forward-slashed, with no leading `./`, none where none remain.</summary>
    public static IReadOnlyList<string>? Clean(IEnumerable<string>? paths)
    {
        var kept = (paths ?? []).Select(g => g.Trim().Replace('\\', '/')).Select(g => { while (g.StartsWith("./", StringComparison.Ordinal)) g = g[2..]; return g; }).Where(g => g.Length > 0).Distinct().ToList();
        return kept.Count == 0 ? null : kept;
    }

    /// <summary>Whether a rule is well formed as the file holds it: a role, an act (the closed list's, a held act, `run` or `*`), a place, a defined effect (an ask names its resolver, no other
    /// does), a pattern for a `run` and for no other act, paths for a landing and for no other act, and who made it.</summary>
    static bool Valid(Rule? s) =>
        s is { Role.Length: > 0, Act.Length: > 0, Place.Length: > 0, By.Length: > 0 }
        && Enum.IsDefined(s.Effect) && (s.Effect == Effect.Ask) == !string.IsNullOrWhiteSpace(s.Resolver) && s.Resolver?.Trim() is not ("deny" or "allow")   // those two are the words of an effect, never of a resolver
        && (s.Act == Act.Run) == !string.IsNullOrWhiteSpace(s.Pattern) && (s.Act is Act.Run or Star || Kinds.Contains(s.Act) || Acts.Held.Contains(s.Act)) && !(s.Effect == Effect.Ask && Acts.Held.Contains(s.Act))
        && (s.Paths ?? []).All(g => !string.IsNullOrWhiteSpace(g)) && (s.Paths is not { Count: > 0 } || s.Act == Act.Land)
        && (s.Effect == Effect.Allow || s.Until is null && s.Session is null) && s.Session is not { Length: 0 };   // only an allow may end: a restriction that lapsed would be a loosening nobody pressed

    /// <summary>What root may write: a valid rule in its clean form. Only a landing's rule names files, only a `run` rule a pattern.</summary>
    static Rule Admitted(Rule s)
    {
        var made = s with { Role = s.Role.Trim(), Act = s.Act.Trim(), Pattern = s.Pattern?.Trim() is { Length: > 0 } p ? p : null, Place = s.Place.Trim(), Paths = Clean(s.Paths), Resolver = s.Effect == Effect.Ask ? s.Resolver?.Trim() : null };
        if (made.Act == Act.Run && made.Pattern is null) throw new AccessRefusedException(Refusal.Field, "a rule for a run needs a pattern");
        if (made.Paths is not null && made.Act != Act.Land) throw new AccessRefusedException(Refusal.Paths, "only a landing's rule names files");
        if (!Valid(made with { By = "-" })) throw new AccessRefusedException(Refusal.Row, "a rule names a known act, a place and an effect");
        return made;
    }

    /// <summary>A write, at once: the rule replaces the one of its key, made now by `by`, its uses afresh.</summary>
    public Task SetAsync(Rule rule, Actor by, CancellationToken ct, bool granted = false) => ChangeAsync(null, _ => rule with { Made = clock.GetUtcNow(), By = by.Id, Used = null, Uses = 0 }, by, ct, granted);

    /// <summary>The removal of the rule of that key, with its uses.</summary>
    public Task RemoveAsync(string role, string act, string? pattern, string place, IReadOnlyList<string>? paths, Actor by, CancellationToken ct, bool granted = false) =>
        ChangeAsync(new Rule(role, act, pattern, place, Clean(paths), Effect.Allow, null, default, ""), _ => null, by, ct, granted);

    /// <summary>The one write: `by` (whose `grant` bounds it here, for every write) takes away the rule `old` names and puts `make` of the policy's own copy of it (its uses
    /// counted once; a rule of the same key is replaced). The first change writes the starting rules out with it, and the fact names who and the old and the new rule. `granted` says the card for `grant` at the place was answered yes for this write, read as that permission: the bound otherwise applies as ever.</summary>
    public async Task ChangeAsync(Rule? old, Func<Rule?, Rule?> make, Actor by, CancellationToken ct, bool granted = false)
    {
        using (await home.LockAsync(Writing, TimeSpan.FromSeconds(30), ct))
        {
            var (file, readable) = Load();
            if (!readable) throw new AccessRefusedException(Refusal.Unreadable, "the policy cannot be read");
            var every = RulesOf(file);
            var dead = every.Where(Gone).ToList();   // swept with this write
            var all = every.Except(dead).ToList();
            var stored = old is null ? null : all.FirstOrDefault(s => Key(s) == Key(old)) ?? throw new AccessRefusedException(Refusal.Gone, "the rule is gone");
            var made = make(stored) is { } wanted ? Admitted(wanted) : null;
            if (made is not null && all.FirstOrDefault(s => Key(s) == Key(made)) is { } same && !Replaces(made, same))
            {
                if (same.Effect == Effect.Allow) return;   // over an equal always it changes nothing
                throw new AccessRefusedException(Refusal.Row, "a rule that ends never takes the place of an ask or a deny");
            }
            var rest = all.Where(s => (stored is null || Key(s) != Key(stored)) && (made is null || Key(s) != Key(made))).ToList();
            var changes = new List<(Rule? Was, Rule? Now)>();
            if (stored is not null) changes.Add((stored, made is not null && Key(made) == Key(stored) ? made : null));
            if (made is not null && (stored is null || Key(made) != Key(stored))) changes.Add((all.FirstOrDefault(s => Key(s) == Key(made)), made));
            foreach (var (was, now) in changes)
                if (Unbound(by, was, now, Alive(all, null), granted) is { } refused) throw new AccessRefusedException(refused, refused == Refusal.Wider ? (now ?? was)!.Role : $"no permission for {Acts.Grant} at {(now ?? was)!.Place}");
            var replaced = stored ?? (made is null ? null : all.FirstOrDefault(s => Key(s) == Key(made)));
            lock (uses) { if (stored is null && made is not null) uses.Remove(Key(made)); else if (made is null) uses.Remove(Key(stored!)); }   // a rule written afresh or removed leaves no counted use behind
            Store(file with { Revision = file.Revision + 1, Rules = [.. rest, .. made is null ? [] : new[] { made }] });
            foreach (var gone in dead) journal.Append(new PolicyFact("rule.expired", gone, Revision: file.Revision + 1));
            journal.Append(new PolicyFact(made is null ? "rule.removed" : replaced is null ? "rule.made" : "rule.changed", replaced, made, by.Id, file.Revision + 1));
        }
        Changed?.Invoke();
    }

    /// <summary>A use of a rule, counted in memory; the first a minute or more past the last write writes them all, and only that write tells Settings. It never waits:
    /// where the lock is held elsewhere, the count waits for the next write.</summary>
    void Used(Rule rule)
    {
        bool due;
        lock (uses) (uses[Key(rule)], due) = ((uses.GetValueOrDefault(Key(rule)).Uses + 1, clock.GetUtcNow()), clock.GetUtcNow() - written >= UsesWithin);
        if (!due) return;
        try { using var _ = home.Lock(Writing, TimeSpan.Zero); if (Load() is (var file, true)) Store(file); else return; }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException) { return; }
        Changed?.Invoke();
    }

    /// <summary>The rules with the uses counted since the policy was last written.</summary>
    IReadOnlyList<Rule> Counted(IReadOnlyList<Rule> rules)
    {
        lock (uses) return [.. rules.Select(s => uses.TryGetValue(Key(s), out var u) ? s with { Uses = s.Uses + u.Uses, Used = u.Last } : s)];
    }

    /// <summary>The one write of the policy, under its writing lock, carrying its rules (the starting ones, where none were written) and the uses counted since the last; what
    /// memory holds is read again after it.</summary>
    void Store(PolicyFile file)
    {
        lock (uses)
            try { home.Write(Record, file with { Rules = Counted(RulesOf(file)) }); uses.Clear(); written = clock.GetUtcNow(); }
            finally { Interlocked.Increment(ref writes); }
    }

    /// <summary>The policy, from memory while the file is as it was read and this policy wrote nothing since, so an ask reads no file; a change, a hand's among
    /// them, is read at once.</summary>
    (PolicyFile File, bool Readable) Load()
    {
        lock (uses)   // a write replaces the file in place, which a reader meeting it half done finds missing or locked: a read waits for the write in this process and never takes the policy for unreadable by it
        {
            var path = Path.Combine(folder, Record + ".json");
            var (before, info) = (Volatile.Read(ref writes), new FileInfo(path));
            var stamp = info.Exists ? (info.LastWriteTimeUtc, info.Length, true) : (default(DateTime), 0L, File.Exists(path + ".spare"));
            if (memory is { } held && held.Stamp == stamp && held.Writes == before) return (held.File, held.Readable);
            var read = Read(path);
            memory = new(stamp, before, read.File, read.Readable);
            return read;
        }
    }

    static (PolicyFile File, bool Readable) Read(string path)
    {
        // The main file alone: the store's spare is an older policy and never stands in for it. A file that is not of this shape (the old `statements`, no `rules`, among them) is unreadable,
        // never read as the starting rules, which would loosen what its root restricted.
        var empty = new PolicyFile(0, null);
        if (!File.Exists(path)) return (empty, !File.Exists(path + ".spare"));
        try
        {
            var file = JsonSerializer.Deserialize<PolicyFile>(FileStore.Text(path), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return file?.Rules is { } rules && rules.All(Valid) ? (file, true) : (empty, false);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return (empty, false); }
    }

    static bool Under(string place, string at) => place == at || place.StartsWith(at + "/", StringComparison.Ordinal);
}
