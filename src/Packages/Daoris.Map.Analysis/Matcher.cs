namespace Daoris.Map;

/// <summary>The one matcher: joins the halves every reader reported, by kind and key (the same text, ignoring case), into edges from consumer to provider. A consume nothing provides is returned apart, never dropped; a consume
/// several other repositories provide is returned as ambiguous, with its candidates, joined to none. A sole self-provider is neither an edge nor unmatched.</summary>
internal static class Matcher
{
    internal sealed class Pairing(Rung rung)
    {
        public Rung Rung { get; set; } = rung;
        public List<Evidence> Consumed { get; } = [];
        public List<Evidence> Provided { get; } = [];
    }

    public static (IReadOnlyDictionary<EdgeKey, Pairing> Edges, IReadOnlyList<Half> Unmatched, IReadOnlyList<Ambiguity> Ambiguous) Match(IReadOnlyList<Half> halves)
    {
        var provides = halves.Where(h => h.Side == Side.Provides).ToLookup(h => h.Surface);
        var edges = new Dictionary<EdgeKey, Pairing>();
        var (unmatched, ambiguous) = (new List<Half>(), new List<Ambiguity>());
        foreach (var consume in halves.Where(h => h.Side == Side.Consumes))
        {
            var joined = provides[consume.Surface].ToList();
            if (joined.Count == 0) { unmatched.Add(consume); continue; }
            joined.RemoveAll(p => p.Evidence.Repo == consume.Evidence.Repo);
            var owners = joined.Select(p => p.Evidence.Repo).Distinct().ToList();
            if (owners.Count > 1) { ambiguous.Add(new Ambiguity(consume, owners)); continue; }
            foreach (var provide in joined)
            {
                var rung = consume.Evidence.Source == "declared" || provide.Evidence.Source == "declared" ? Rung.Declared : Rung.Resolved;
                var key = new EdgeKey(consume.Evidence.Repo, provide.Evidence.Repo, provide.Surface);
                if (!edges.TryGetValue(key, out var pairing)) edges[key] = pairing = new Pairing(rung);
                pairing.Rung = (Rung)Math.Min((int)pairing.Rung, (int)rung);
                if (!pairing.Consumed.Contains(consume.Evidence)) pairing.Consumed.Add(consume.Evidence);
                if (!pairing.Provided.Contains(provide.Evidence)) pairing.Provided.Add(provide.Evidence);
            }
        }
        return (edges, unmatched, ambiguous);
    }
}
