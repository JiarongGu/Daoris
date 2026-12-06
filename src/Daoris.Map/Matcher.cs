namespace Daoris.Map;

/// <summary>The one matcher: joins the halves every reader reported, by kind and key, into edges from consumer to provider. A consume nothing provides is returned apart, never dropped; a consume only its own
/// repository provides is neither an edge nor unmatched. Names that merely look alike never join; the one looser rule (an image's last path segment) makes its edge `inferred`.</summary>
internal static class Matcher
{
    internal sealed class Pairing(Rung rung)
    {
        public Rung Rung { get; set; } = rung;
        public List<Evidence> Consumed { get; } = [];
        public List<Evidence> Provided { get; } = [];
    }

    static (string, string) Exact(Surface s) => (s.Kind.ToLowerInvariant(), s.Key.ToLowerInvariant());

    static (string, string)? Loose(Surface s) =>
        s is { Kind: "infra" } && s.Key.StartsWith("image/", StringComparison.OrdinalIgnoreCase) ? ("infra", ("image/" + s.Key[(s.Key.LastIndexOf('/') + 1)..]).ToLowerInvariant()) : null;

    public static (IReadOnlyDictionary<EdgeKey, Pairing> Edges, IReadOnlyList<Half> Unmatched) Match(IReadOnlyList<Half> halves)
    {
        var provides = halves.Where(h => h.Side == Side.Provides).ToList();
        var exact = provides.ToLookup(h => Exact(h.Surface));
        var loose = provides.Where(h => Loose(h.Surface) is not null).ToLookup(h => Loose(h.Surface)!.Value);
        var edges = new Dictionary<EdgeKey, Pairing>();
        var unmatched = new List<Half>();
        foreach (var consume in halves.Where(h => h.Side == Side.Consumes))
        {
            var joined = exact[Exact(consume.Surface)].ToList();
            var isLoose = joined.Count == 0 && Loose(consume.Surface) is not null;
            if (isLoose) joined = [.. loose[Loose(consume.Surface)!.Value]];
            if (joined.Count == 0) { unmatched.Add(consume); continue; }
            foreach (var provide in joined.Where(p => p.Evidence.Repo != consume.Evidence.Repo))
            {
                var rung = isLoose ? Rung.Inferred : consume.Evidence.Source == "declared" || provide.Evidence.Source == "declared" ? Rung.Declared : Rung.Resolved;
                var key = new EdgeKey(consume.Evidence.Repo, provide.Evidence.Repo, provide.Surface);
                if (!edges.TryGetValue(key, out var pairing)) edges[key] = pairing = new Pairing(rung);
                pairing.Rung = (Rung)Math.Min((int)pairing.Rung, (int)rung);
                if (!pairing.Consumed.Contains(consume.Evidence)) pairing.Consumed.Add(consume.Evidence);
                if (!pairing.Provided.Contains(provide.Evidence)) pairing.Provided.Add(provide.Evidence);
            }
        }
        return (edges, unmatched);
    }
}
