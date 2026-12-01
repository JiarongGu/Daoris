using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Daoris.Kernel;

namespace Daoris.Work;

sealed record RiskFile(int Revision, IReadOnlyList<RiskRow>? Rows);
sealed record RiskFact(string Type, string? Kind = null, string? Place = null, string? Actor = null, string? Class = null, string? Rule = null,
    int Revision = 0, string? Proposal = null, string? Digest = null, string? By = null);
sealed record PolicyFact(string Type, string Id, string Digest, IReadOnlyList<RiskRow> Rows, int BaseRevision);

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
        "data.delete", "unclassed", PolicyChange,
    };

    /// <summary>`unclassed` is what a builder's ask is when Lines' table cannot class it: the `permissions` role's, a permission-reviewing agent, until a row says otherwise. Only history, deletion and the policy itself are the owner's.</summary>
    static readonly IReadOnlyList<RiskRow> Seed =
    [
        new("history.rewrite", "machine", "owner", null),
        new("data.delete", "machine", "owner", null),
        new("unclassed", "machine", "role", "permissions"),
    ];

    readonly string folder;
    readonly FileStore home;
    readonly FactLog<RiskFact> journal;
    readonly FactLog<PolicyFact> proposals;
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

        // The narrowest place wins; at one place an exact kind beats `*`; at equal precision the stricter class wins.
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

    /// <summary>The row that decides `kind` at `place` over the seed and these rows, or none: the one rule of the walk above, which the Settings page reads too.</summary>
    internal static RiskRow? Effective(IEnumerable<RiskRow> rows, string kind, string place) =>
        Seed.Concat(rows).Where(r => Covers(r, kind, place)).OrderByDescending(r => (Depth(r.Place), r.Kind == kind, Rank(r))).FirstOrDefault();

    /// <summary>The acts the owner may set, in order (the policy change is fixed).</summary>
    internal static IReadOnlyList<string> Settable => [.. Kinds.Where(k => k != PolicyChange).OrderBy(k => k, StringComparer.Ordinal)];

    /// <summary>The record as the file holds it, with whether it can be read.</summary>
    internal (int Revision, IReadOnlyList<RiskRow> Rows, bool Readable) Standing()
    {
        var (file, readable) = Load();
        return (file.Revision, file.Rows ?? [], readable);
    }

    internal static bool Seeded(RiskRow row) => Seed.Contains(row);

    static int Rank(RiskRow row) => row.Class switch { "none" => 0, "role" => 1, _ => 2 };

    /// <summary>A row is well formed when it names a known kind (or `*`), a place and a class of none, role or owner; role names its role.</summary>
    static bool Valid(RiskRow? row) =>
        row is { Kind: { } kind, Place: { } place, Class: { } cls }
        && (kind == "*" || Kinds.Contains(kind)) && !string.IsNullOrWhiteSpace(place)
        && (cls is "none" or "owner" || cls == "role" && !string.IsNullOrWhiteSpace(row.Role));

    static string Digest(IReadOnlyList<RiskRow> rows) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(rows, new JsonSerializerOptions(JsonSerializerDefaults.Web))))).ToLowerInvariant();

    public Proposal Propose(IReadOnlyList<RiskRow> rows)
    {
        foreach (var row in rows)
        {
            if (row?.Kind == PolicyChange) throw WorkWords.Refuse("policy.change is fixed", WorkWords.RefusedFixed);
            if (!Valid(row)) throw WorkWords.Refuse("a row names a known kind, a place and a class", WorkWords.RefusedRow);
        }
        var digest = Digest(rows);
        var proposal = new Proposal("p-" + Guid.NewGuid().ToString("N")[..8], digest, rows);
        proposals.Append(new PolicyFact("proposed", proposal.Id, digest, rows, Load().File.Revision));
        return proposal;
    }

    /// <summary>The owner's channel, the proposal's id and its digest, on the revision the proposal was made on.</summary>
    public async Task AcceptAsync(string id, string digest, Actor by, CancellationToken ct)
    {
        if (by.Kind != ActorKind.Owner) throw WorkWords.Refuse("only the owner's own channel changes the policy", WorkWords.RefusedChannel);
        using var _ = await home.LockAsync("risk-write", TimeSpan.FromSeconds(30), ct);
        var proposal = proposals.Read().Select(e => e.Fact).FirstOrDefault(f => f.Type == "proposed" && f.Id == id)
            ?? throw WorkWords.Refuse($"no proposal {id}", WorkWords.RefusedProposal);
        if (!string.Equals(Digest(proposal.Rows), digest, StringComparison.OrdinalIgnoreCase)) throw WorkWords.Refuse("the digest does not match", WorkWords.RefusedDigest);
        var current = Load().File.Revision;
        if (current != proposal.BaseRevision) throw WorkWords.Refuse("the policy moved since this was proposed", WorkWords.RefusedStale);
        home.Write(Record, new RiskFile(current + 1, proposal.Rows));
        journal.Append(new RiskFact("policy.changed", Revision: current + 1, Proposal: id, Digest: proposal.Digest, By: by.Id));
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
