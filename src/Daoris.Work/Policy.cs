using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Work;

sealed record RiskFile(int Revision, IReadOnlyList<RiskRow>? Rows);
sealed record RiskFact(string Type, string? Kind = null, string? Place = null, string? Actor = null, string? Class = null, string? Rule = null,
    int Revision = 0, string? Proposal = null, string? Digest = null, string? By = null);
/// <summary>One thing the owner picked: the row at a kind and place the proposal sets (null clears it). A proposal's picks are what it changes, kept apart from the rows it
/// would leave, so a record that moved since is not reverted by it.</summary>
sealed record RiskPick(string Kind, string Place, RiskRow? Row);
/// <summary>The proposals log: `proposed` (its rows, the record's revision it was made on and its picks), then `declined`, `withdrawn` or `accepted` closes it.</summary>
sealed record PolicyFact(string Type, string Id, string Digest = "", IReadOnlyList<RiskRow>? Rows = null, int BaseRevision = 0, IReadOnlyList<RiskPick>? Picks = null);
/// <summary>The newest proposal not yet closed, with when it was made.</summary>
sealed record OpenProposal(Proposal Proposal, DateTimeOffset At, IReadOnlyList<RiskPick> Picks);

/// <summary>The one judge. The record is `risk.json` in the home, read on every call; the seed is the base layer and a row of the
/// record at a place at least as narrow overrides it. Unreadable gives every act `owner`, said once; an unknown class reads owner.</summary>
sealed class Policy
{
    public const string PolicyChange = "policy.change";
    const string Record = "risk";

    /// <summary>The closed list of act kinds, compared exactly; a kind outside it is the owner's. A later slice adds its own here.</summary>
    static readonly HashSet<string> Kinds = new(StringComparer.Ordinal)
    {
        "work.done", "work.accept", "task.approve", "work.recover", "line.land", "remote.push", "release.start", "publish.outside",
        "spend.money", "direction.set", "check.narrow", "agent.version", "reach.widen", "command.change", "history.rewrite",
        "data.delete", "unclassed", "quest.publish", PolicyChange,
    };

    /// <summary>`unclassed` is what a builder's ask is when Lines' table cannot class it: the `permissions` role's, a permission-reviewing agent, until a row says otherwise; publishing a quest for another repository is the `supervisor` role's (agents review agents). Only history, deletion and the policy itself are the owner's.</summary>
    static readonly IReadOnlyList<RiskRow> Seed =
    [
        new("history.rewrite", "machine", "owner", null),
        new("data.delete", "machine", "owner", null),
        new("unclassed", "machine", "role", "permissions"),
        new("quest.publish", "machine", "role", "supervisor"),
    ];

    readonly string folder;
    readonly FileStore home;
    readonly FactLog<RiskFact> journal;
    readonly FactLog<PolicyFact> proposals;
    readonly object gate = new();
    bool unreadableSaid;

    public Policy(string folder, IClock clock)
    {
        this.folder = folder;
        home = new FileStore(folder);
        journal = new FactLog<RiskFact>(folder, "risk", clock);
        proposals = new FactLog<PolicyFact>(folder, "policy", clock);
        unreadableSaid = journal.Fold(false, (said, f) => f.Type switch { "risk.unreadable" => true, "risk.restored" => false, _ => said });
    }

    public Verdict Judge(Act act)
    {
        if (act.Kind == PolicyChange) return Hold(act, new Verdict(Class.Owner, null, "fixed", "changing the policy is always the owner's"), 0);
        var (file, readable) = Load();
        if (!readable)
        {
            if (!unreadableSaid) { journal.Append(new RiskFact("risk.unreadable")); unreadableSaid = true; }
            return Hold(act, new Verdict(Class.Owner, null, "unreadable", "the risk record cannot be read, so every act is the owner's"), 0);
        }
        if (unreadableSaid) { journal.Append(new RiskFact("risk.restored", Revision: file.Revision)); unreadableSaid = false; }

        if (!Kinds.Contains(act.Kind))
            return Hold(act, new Verdict(Class.Owner, null, "unknown-kind", $"'{act.Kind}' is not a kind the policy knows, so the owner's"), file.Revision);

        // The narrowest place wins; at one place an exact kind beats `*`; at equal precision the stricter class wins, and at equal strictness the record's row.
        var row = Effective(file.Rows ?? [], act.Kind, act.Place);
        if (row is null) return new Verdict(Class.None, null, "default", $"nothing restricts {act.Kind} here (revision {file.Revision})");
        var rule = $"{row.Place} {row.Kind}";
        var verdict = Rank(row) switch
        {
            0 => new Verdict(Class.None, null, rule, $"passes at {row.Place} (revision {file.Revision})"),
            1 => new Verdict(Class.Role, row.Role, rule, $"{row.Role} answers (revision {file.Revision})"),
            _ => new Verdict(Class.Owner, null, rule, $"the owner's (revision {file.Revision})"),
        };
        return Hold(act, verdict, file.Revision);
    }

    /// <summary>The row that decides `kind` at `place` over the seed and these rows, or none: the one rule of the walk above, which the Settings page reads too. At equal
    /// precision and strictness the record's row beats the seed's.</summary>
    internal static RiskRow? Effective(IEnumerable<RiskRow> rows, string kind, string place) => Decider(rows, kind, place)?.Row;

    /// <summary>The deciding row and whether the record (not the seed) holds it.</summary>
    internal static (RiskRow Row, bool FromRecord)? Decider(IEnumerable<RiskRow> rows, string kind, string place) =>
        Seed.Select(r => (Row: r, FromRecord: false)).Concat(rows.Select(r => (Row: r, FromRecord: true)))
            .Where(c => Covers(c.Row, kind, place)).OrderByDescending(c => (Depth(c.Row.Place), c.Row.Kind == kind, Rank(c.Row), c.FromRecord)).Cast<(RiskRow, bool)?>().FirstOrDefault();

    /// <summary>The record with the owner's picks laid over it: each pick replaces the row at its kind and place (a null row clears it).</summary>
    internal static IReadOnlyList<RiskRow> Apply(IEnumerable<RiskRow> record, IEnumerable<RiskPick> picks)
    {
        var list = picks.ToList();
        return [.. record.Where(r => !list.Any(p => p.Kind == r.Kind && p.Place == r.Place)), .. list.Where(p => p.Row is not null).Select(p => p.Row!)];
    }

    /// <summary>What <paramref name="rows"/> change over the record, by kind and place.</summary>
    internal static IReadOnlyList<RiskPick> Diff(IReadOnlyList<RiskRow> record, IReadOnlyList<RiskRow> rows) =>
    [
        .. record.Select(r => (r.Kind, r.Place)).Union(rows.Select(r => (r.Kind, r.Place))).Order().Select(k => new RiskPick(k.Kind, k.Place,
            rows.FirstOrDefault(r => (r.Kind, r.Place) == k))).Where(p => p.Row != record.FirstOrDefault(r => r.Kind == p.Kind && r.Place == p.Place)),
    ];

    /// <summary>Tells each time a verb changed the proposals or the record (a proposal, a decline, an accept), so the rows that show them are read again.</summary>
    internal event Action? Changed;

    /// <summary>The acts the owner may set, in order (the policy change is fixed).</summary>
    internal static IReadOnlyList<string> Settable => [.. Kinds.Where(k => k != PolicyChange).OrderBy(k => k, StringComparer.Ordinal)];

    /// <summary>The record as the file holds it, with whether it can be read.</summary>
    internal (int Revision, IReadOnlyList<RiskRow> Rows, bool Readable) Standing()
    {
        var (file, readable) = Load();
        return (file.Revision, file.Rows ?? [], readable);
    }

    static int Rank(RiskRow row) => row.Class switch { "none" => 0, "role" => 1, _ => 2 };

    /// <summary>A row is well formed when it names a known kind (or `*`), a place and a class of none, role or owner; role names its role.</summary>
    static bool Valid(RiskRow? row) =>
        row is { Kind: { } kind, Place: { } place, Class: { } cls }
        && (kind == "*" || Kinds.Contains(kind)) && !string.IsNullOrWhiteSpace(place)
        && (cls is "none" or "owner" || cls == "role" && !string.IsNullOrWhiteSpace(row.Role));

    static string Digest(IReadOnlyList<RiskRow> rows) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(rows, new JsonSerializerOptions(JsonSerializerDefaults.Web))))).ToLowerInvariant();

    /// <summary>Proposes rows as the record; what they change over the record now is the proposal's picks. A console's proposal and the window's are the same fact.</summary>
    public Proposal Propose(IReadOnlyList<RiskRow> rows)
    {
        foreach (var row in rows)
        {
            if (row?.Kind == PolicyChange) throw WorkWords.Refuse("policy.change is fixed", WorkWords.RefusedFixed);
            if (!Valid(row)) throw WorkWords.Refuse("a row names a known kind, a place and a class", WorkWords.RefusedRow);
        }
        Proposal proposal;
        lock (gate) proposal = Write(rows);
        Changed?.Invoke();
        return proposal;
    }

    Proposal Write(IReadOnlyList<RiskRow> rows)
    {
        var (file, _) = Load();
        var proposal = new Proposal("p-" + Guid.NewGuid().ToString("N")[..8], Digest(rows), rows);
        proposals.Append(new PolicyFact("proposed", proposal.Id, proposal.Digest, rows, file.Revision, Diff(file.Rows ?? [], rows)));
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
            var rows = Apply(file.Rows ?? [], picks);
            proposals.Append(new PolicyFact("withdrawn", open.Id));
            if (Diff(file.Rows ?? [], rows).Count == 0) return null;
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
        using var _ = await home.LockAsync("risk-write", TimeSpan.FromSeconds(30), ct);
        var proposal = proposals.Read().Select(e => e.Fact).FirstOrDefault(f => f.Type == "proposed" && f.Id == id)
            ?? throw WorkWords.Refuse($"no proposal {id}", WorkWords.RefusedProposal);
        if (!string.Equals(Digest(proposal.Rows ?? []), digest, StringComparison.OrdinalIgnoreCase)) throw WorkWords.Refuse("the digest does not match", WorkWords.RefusedDigest);
        var current = Load().File.Revision;
        if (current != proposal.BaseRevision) throw WorkWords.Refuse("the policy moved since this was proposed", WorkWords.RefusedStale);
        home.Write(Record, new RiskFile(current + 1, proposal.Rows));
        journal.Append(new RiskFact("policy.changed", Revision: current + 1, Proposal: id, Digest: proposal.Digest, By: by.Id));
        proposals.Append(new PolicyFact("accepted", id));
        Changed?.Invoke();
    }

    /// <summary>A hold (role or owner) is recorded with its rule and revision; a pass is not.</summary>
    Verdict Hold(Act act, Verdict verdict, int revision)
    {
        if (verdict.Class != Class.None)
            journal.Append(new RiskFact("risk.judged", act.Kind, act.Place, act.Actor, verdict.Class.ToString().ToLowerInvariant(), verdict.Rule, revision));
        return verdict;
    }

    (RiskFile File, bool Readable) Load()
    {
        // The main file alone: the store's spare is an older record and never stands in for it.
        var path = Path.Combine(folder, Record + ".json");
        var empty = new RiskFile(0, []);
        if (!File.Exists(path)) return (empty, !File.Exists(path + ".spare"));
        try
        {
            var file = JsonSerializer.Deserialize<RiskFile>(File.ReadAllText(path), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return file is not null && (file.Rows ?? []).All(Valid) ? (file, true) : (empty, false);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return (empty, false); }
    }

    static bool Covers(RiskRow row, string kind, string place) =>
        (row.Kind == kind || row.Kind == "*") && (place == row.Place || place.StartsWith(row.Place + "/", StringComparison.Ordinal));

    static int Depth(string place) => place.Split('/').Length;
}
