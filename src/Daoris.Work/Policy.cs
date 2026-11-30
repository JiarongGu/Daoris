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

    static readonly IReadOnlyList<RiskRow> Seed =
    [
        new("history.rewrite", "machine", "owner", null),
        new("data.delete", "machine", "owner", null),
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

        var rows = Seed.Concat(file.Rows ?? []).Where(r => Covers(r, act)).ToList();
        if (rows.Count == 0) return new Verdict(Class.None, null, "default", $"nothing restricts {act.Kind} here (revision {file.Revision})");
        var depth = rows.Max(r => Depth(r.Place));
        var row = rows.Last(r => Depth(r.Place) == depth);
        var rule = $"{row.Place} {row.Kind}";
        var verdict = row.Class?.ToLowerInvariant() switch
        {
            "none" => new Verdict(Class.None, null, rule, $"passes at {row.Place} (revision {file.Revision})"),
            "role" when !string.IsNullOrWhiteSpace(row.Role) => new Verdict(Class.Role, row.Role, rule, $"{row.Role} answers (revision {file.Revision})"),
            "owner" => new Verdict(Class.Owner, null, rule, $"the owner's (revision {file.Revision})"),
            _ => new Verdict(Class.Owner, null, rule, $"class '{row.Class}' is not known, so the owner's (revision {file.Revision})"),
        };
        return Hold(act, verdict, file.Revision);
    }

    public Proposal Propose(IReadOnlyList<RiskRow> rows)
    {
        foreach (var row in rows)
        {
            if (string.IsNullOrWhiteSpace(row.Kind) || string.IsNullOrWhiteSpace(row.Place)) throw WorkWords.Refuse("a row names its kind and place", WorkWords.RefusedRow);
            if (row.Kind == PolicyChange) throw WorkWords.Refuse("policy.change is fixed", WorkWords.RefusedFixed);
        }
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(rows, new JsonSerializerOptions(JsonSerializerDefaults.Web))))).ToLowerInvariant();
        var proposal = new Proposal("p-" + Guid.NewGuid().ToString("N")[..8], digest, rows);
        proposals.Append(new PolicyFact("proposed", proposal.Id, digest, rows, Load().File.Revision));
        return proposal;
    }

    /// <summary>The owner's channel, the proposal's id and its digest, on the revision the proposal was made on.</summary>
    public async Task AcceptAsync(string id, string digest, Channel channel, CancellationToken ct)
    {
        if (!channel.IsOwner) throw WorkWords.Refuse("only the owner's own channel changes the policy", WorkWords.RefusedChannel);
        using var _ = await home.LockAsync("risk-write", TimeSpan.FromSeconds(30), ct);
        var proposal = proposals.Read().Select(e => e.Fact).FirstOrDefault(f => f.Type == "proposed" && f.Id == id)
            ?? throw WorkWords.Refuse($"no proposal {id}", WorkWords.RefusedProposal);
        if (!string.Equals(proposal.Digest, digest, StringComparison.OrdinalIgnoreCase)) throw WorkWords.Refuse("the digest does not match", WorkWords.RefusedDigest);
        var current = Load().File.Revision;
        if (current != proposal.BaseRevision) throw WorkWords.Refuse("the policy moved since this was proposed", WorkWords.RefusedStale);
        home.Write(Record, new RiskFile(current + 1, proposal.Rows));
        journal.Append(new RiskFact("policy.changed", Revision: current + 1, Proposal: id, Digest: proposal.Digest, By: $"{channel.Door}:{channel.Who}"));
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
        var file = home.Read<RiskFile>(Record);
        if (file is null) return (new RiskFile(0, []), !Exists());
        return (file, file.Rows is null || file.Rows.All(r => !string.IsNullOrWhiteSpace(r.Kind) && !string.IsNullOrWhiteSpace(r.Place)));
    }

    bool Exists() => File.Exists(Path.Combine(folder, Record + ".json")) || File.Exists(Path.Combine(folder, Record + ".json.spare"));

    static bool Covers(RiskRow row, Act act) =>
        (row.Kind == act.Kind || row.Kind == "*") && (act.Place == row.Place || act.Place.StartsWith(row.Place + "/", StringComparison.Ordinal));

    static int Depth(string place) => place.Split('/').Length;
}
